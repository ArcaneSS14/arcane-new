using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Content.Arcane.Server.EntityCloner.Components;
using Content.Arcane.Server.PdaMessenger;
using Content.Server.Administration.Managers;
using Content.Server.DeviceNetwork.Systems;
using Content.Server.NameIdentifier;
using Content.Shared.Administration;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.Interaction;
using Content.Shared.Mind.Components;
using Content.Shared.NameIdentifier;
using Content.Shared.NameModifier.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Timing.Components;
using Content.Shared.Timing.Systems;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Content.Arcane.Server.EntityCloner;

/// <summary>
/// Клонирует предмет через сериализацию сущности в YAML и загрузку как новой сущности.
/// Переносятся сериализуемые компоненты, включая добавленные в рантайме, и изменённые поля с [DataField].
/// Компоненты, исключённые из YAML через [UnsavedComponent], не сохраняются.
/// Регистрации в серверных реестрах, зависящие от MapInit, переинициализируются точечно для клона.
/// </summary>
public sealed partial class EntityClonerSystem : EntitySystem
{
    /// <summary>Предел числа сущностей в клонируемом графе (цель и её Transform-потомки).</summary>
    public const int MaxCloneEntities = 256;

    /// <summary>Предел глубины вложенности Transform-потомков (корень — уровень 0).</summary>
    public const int MaxCloneDepth = 32;

    /// <summary>Предел размера YAML-представления клона в символах.</summary>
    public const int MaxCloneYamlChars = 1024 * 1024;

    [Dependency] private IAdminManager _adminManager = default!;
    [Dependency] private IDependencyCollection _dependencies = default!;
    [Dependency] private DeviceNetworkSystem _deviceNetwork = default!;
    [Dependency] private MapLoaderSystem _mapLoader = default!;
    [Dependency] private NameIdentifierSystem _nameIdentifiers = default!;
    [Dependency] private NameModifierSystem _nameModifiers = default!;
    [Dependency] private NetworkConfiguratorSystem _networkConfigurators = default!;
    [Dependency] private PdaMessengerCartridgeSystem _pdaMessenger = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UseDelaySystem _useDelay = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<EntityClonerComponent, AfterInteractEvent>(OnAfterInteract);
    }

    private void OnAfterInteract(Entity<EntityClonerComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;

        if (target == ent.Owner)
            return;

        if (!_adminManager.HasAdminFlag(args.User, AdminFlags.Spawn))
        {
            _popup.PopupEntity(Loc.GetString("entity-cloner-popup-no-permission"), ent.Owner, args.User);
            return;
        }

        if (TryComp(ent.Owner, out UseDelayComponent? useDelay) && _useDelay.IsDelayed((ent.Owner, useDelay)))
            return;

        // Карты, сетки и сущности с разумом (игроки/мобы) не клонируем.
        if (IsCloneRestricted(target))
        {
            _popup.PopupEntity(Loc.GetString("entity-cloner-popup-restricted"), ent.Owner, args.User);
            return;
        }

        if (!TryClone(target, out var clone))
        {
            _popup.PopupEntity(Loc.GetString("entity-cloner-popup-failed"), ent.Owner, args.User);
            return;
        }

        // Клон загружается в null-space — переносим его к пользователю.
        var coords = _transform.GetMoverCoordinates(args.User);
        _transform.SetCoordinates(clone, coords);

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("entity-cloner-popup-success"), clone, args.User);

        if (useDelay != null)
            _useDelay.TryResetDelay((ent.Owner, useDelay));

        if (ent.Comp.DeleteOriginal)
            QueueDel(target);

        if (ent.Comp.DeleteSelf)
            QueueDel(ent.Owner);
    }

    /// <summary>
    /// Запрещено ли клонировать сущность: карты, сетки, сущности с разумом (игроки/мобы),
    /// а также графы, превышающие <see cref="MaxCloneEntities"/> или <see cref="MaxCloneDepth"/>.
    /// Проверяются также все вложенные Transform-потомки, которые сериализуются вместе с целью.
    /// </summary>
    public bool IsCloneRestricted(EntityUid target)
    {
        return !TryCollectCloneGraph(target, out _);
    }

    /// <summary>
    /// Собирает разрешённый к клонированию граф (цель и её Transform-потомки),
    /// проверяя запрещённые компоненты и лимиты глубины/числа сущностей.
    /// </summary>
    private bool TryCollectCloneGraph(EntityUid target, out HashSet<EntityUid> entities)
    {
        entities = new HashSet<EntityUid>();
        var pending = new Stack<(EntityUid Uid, int Depth)>();
        pending.Push((target, 0));

        while (pending.Count > 0)
        {
            var (uid, depth) = pending.Pop();

            if (depth > MaxCloneDepth || entities.Count >= MaxCloneEntities)
                return false;

            if (HasComp<MapComponent>(uid)
                || HasComp<MapGridComponent>(uid)
                || HasComp<MindContainerComponent>(uid))
            {
                return false;
            }

            if (!entities.Add(uid))
                continue;

            if (!TryComp(uid, out TransformComponent? xform))
                continue;

            using var children = xform.ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                if (depth + 1 > MaxCloneDepth || entities.Count + pending.Count >= MaxCloneEntities)
                    return false;

                pending.Push((child, depth + 1));
            }
        }

        return true;
    }

    /// <summary>
    /// Сериализует сущность и загружает её копию в null-space. Клон получает новый EntityUid.
    /// </summary>
    public bool TryClone(EntityUid target, out EntityUid clone)
    {
        clone = EntityUid.Invalid;

        if (!TryCollectCloneGraph(target, out var allowedEntities))
        {
            Log.Warning($"EntityCloner: {ToPrettyString(target)} превышает лимиты клонирования или содержит запрещённые сущности");
            return false;
        }

        string yaml;
        try
        {
            // Используем EntitySerializer напрямую, а не MapLoaderSystem.TrySaveEntity:
            // тот поднимает глобальный BeforeSerializationEvent для всей карты цели,
            // из-за чего срабатывают хуки сохранения карты и меняют посторонние сущности.
            // MissingEntityBehaviour.Ignore не даёт автоматически включить в граф внешние
            // сущности (например, MindBase в null-space): такие ссылки сохраняются как invalid.
            var options = SerializationOptions.Default with
            {
                Category = FileCategory.Entity,
                MissingEntityBehaviour = MissingEntityBehaviour.Ignore,
            };

            var serializer = new EntitySerializer(_dependencies, options);
            serializer.SerializeEntityRecursive(target);
            if (serializer.GetCategory() != FileCategory.Entity)
            {
                Log.Error($"EntityCloner: не удалось сериализовать {ToPrettyString(target)} как отдельную сущность");
                return false;
            }

            // Проверяем фактический набор сериализованных сущностей до загрузки:
            // в него не должно попасть ничего вне проверенного Transform-поддерева цели.
            if (serializer.EntityData.Count == 0 || serializer.EntityData.Count > MaxCloneEntities)
            {
                Log.Warning($"EntityCloner: недопустимое число сущностей ({serializer.EntityData.Count}) при клонировании {ToPrettyString(target)}");
                return false;
            }

            foreach (var (uid, _) in serializer.EntityData.Values)
            {
                if (!allowedEntities.Contains(uid))
                {
                    Log.Warning($"EntityCloner: в граф клона {ToPrettyString(target)} попала неразрешённая сущность {ToPrettyString(uid)}");
                    return false;
                }
            }

            var data = serializer.Write();
            var document = new YamlDocument(data.ToYaml());
            var stream = new YamlStream { document };
            using var writer = new LimitedStringWriter(CultureInfo.InvariantCulture, MaxCloneYamlChars);
            stream.Save(new YamlMappingFix(new Emitter(writer)), false);
            yaml = writer.ToString();
        }
        catch (CloneYamlLimitException)
        {
            Log.Warning($"EntityCloner: YAML клона {ToPrettyString(target)} превышает лимит ({MaxCloneYamlChars} символов)");
            return false;
        }
        catch (Exception e)
        {
            Log.Error($"EntityCloner: не удалось сериализовать {ToPrettyString(target)}: {e}");
            return false;
        }

        using var reader = new StringReader(yaml);
        try
        {
            if (!_mapLoader.TryLoadEntity(reader, "EntityCloner", out var loaded) || loaded is not { } cloneEnt)
                return false;

            clone = cloneEnt.Owner;
            ReinitializeCloneRegistrations(clone);
            return true;
        }
        catch (Exception e)
        {
            Log.Error($"EntityCloner: не удалось загрузить копию {ToPrettyString(target)}: {e}");

            if (clone.IsValid())
                QueueDel(clone);

            clone = EntityUid.Invalid;
            return false;
        }
    }

    /// <summary>
    /// Загрузчик через <see cref="MapLoaderSystem.TryLoadEntity"/> не вызывает MapInit,
    /// поэтому регистрации в серверных реестрах, которые обычно создаются в MapInit,
    /// нужно переинициализировать для клона отдельно, не повторяя одноразовую инициализацию других компонентов.
    /// </summary>
    private void ReinitializeCloneRegistrations(EntityUid root)
    {
        var entities = new List<EntityUid>();
        var pending = new Stack<EntityUid>();
        pending.Push(root);

        while (pending.Count > 0)
        {
            var uid = pending.Pop();
            entities.Add(uid);

            if (!TryComp(uid, out TransformComponent? xform))
                continue;

            using var children = xform.ChildEnumerator;
            while (children.MoveNext(out var child))
                pending.Push(child);
        }

        // Сначала выдаём новые адреса всем устройствам клона: конфигураторы могут ссылаться
        // на устройства, которые обходятся позже них.
        foreach (var uid in entities)
            ReinitializeClonedDeviceNetwork(uid);

        foreach (var uid in entities)
            ReinitializeClonedNetworkConfigurator(uid);

        foreach (var uid in entities)
        {
            ReinitializeClonedNameIdentifier(uid);
            ReinitializeClonedPdaMessengerId(uid);
        }
    }

    /// <summary>
    /// Сетевое устройство клона не должно делить адрес с оригиналом: DeviceNet.Remove ищет устройство
    /// по адресу без проверки владельца, поэтому удаление клона с исходным адресом сняло бы запись оригинала.
    /// Клон получает новый адрес и заново подключается, если включён AutoConnect.
    /// </summary>
    private void ReinitializeClonedDeviceNetwork(EntityUid uid)
    {
        if (!TryComp<DeviceNetworkComponent>(uid, out var device))
            return;

        device.Address = string.Empty;
        device.CustomAddress = false;

        if (device.ReceiveFrequency == null
            && device.ReceiveFrequencyId != null
            && ProtoMan.TryIndex(device.ReceiveFrequencyId, out var receive))
        {
            device.ReceiveFrequency = receive.Frequency;
        }

        if (device.TransmitFrequency == null
            && device.TransmitFrequencyId != null
            && ProtoMan.TryIndex(device.TransmitFrequencyId, out var transmit))
        {
            device.TransmitFrequency = transmit.Frequency;
        }

        Dirty(uid, device);

        // Повторяем только сетевую часть OnMapInit из DeviceNetworkSystem.
        if (device.AutoConnect)
            _deviceNetwork.ConnectDevice((uid, device));
    }

    /// <summary>
    /// В сохранённых устройствах конфигуратора строковые ключи — это адреса устройств.
    /// После выдачи клону новых адресов пересобираем ключи внутренних устройств,
    /// чтобы не оставались адреса оригинала и не возникало конфликтов при добавлении устройств.
    /// </summary>
    private void ReinitializeClonedNetworkConfigurator(EntityUid uid)
    {
        if (TryComp<NetworkConfiguratorComponent>(uid, out var configurator))
            _networkConfigurators.RefreshSavedDeviceAddresses((uid, configurator));
    }

    /// <summary>
    /// Выделяет клону собственный идентификатор из пула, чтобы при удалении клона
    /// NameIdentifierSystem не вернул в пул идентификатор, всё ещё занятый оригиналом.
    /// </summary>
    private void ReinitializeClonedNameIdentifier(EntityUid uid)
    {
        if (!TryComp<NameIdentifierComponent>(uid, out var identifier)
            || identifier.Group is null
            || !ProtoMan.Resolve(identifier.Group, out var group))
        {
            return;
        }

        identifier.FullIdentifier = _nameIdentifiers.GenerateUniqueNameModifier(group, out identifier.Identifier);
        Dirty(uid, identifier);
        _nameModifiers.RefreshNameModifiers(uid);
    }

    /// <summary>
    /// Копия личной карты не должна использовать мессенджер-идентификатор оригинала.
    /// </summary>
    private void ReinitializeClonedPdaMessengerId(EntityUid uid)
    {
        if (TryComp<PdaMessengerIdComponent>(uid, out var messengerId))
            _pdaMessenger.AssignFreshId((uid, messengerId));
    }

    /// <summary>
    /// Ограничивает размер YAML-представления клона прямо во время записи,
    /// не давая собрать в памяти строку сверх <see cref="MaxCloneYamlChars"/>.
    /// </summary>
    private sealed class LimitedStringWriter : StringWriter
    {
        private readonly int _maxChars;
        private int _written;

        public LimitedStringWriter(IFormatProvider formatProvider, int maxChars)
            : base(formatProvider)
        {
            _maxChars = maxChars;
        }

        private void Reserve(int count)
        {
            if (count > _maxChars - _written)
                throw new CloneYamlLimitException();

            _written += count;
        }

        public override void Write(char value)
        {
            Reserve(1);
            base.Write(value);
        }

        public override void Write(string? value)
        {
            if (value == null)
                return;

            Reserve(value.Length);
            base.Write(value);
        }

        public override void Write(char[]? buffer)
        {
            if (buffer == null)
                return;

            Write(buffer, 0, buffer.Length);
        }

        public override void Write(char[]? buffer, int index, int count)
        {
            if (buffer == null)
            {
                if (count != 0)
                    throw new ArgumentNullException(nameof(buffer));

                return;
            }

            Reserve(count);
            base.Write(buffer, index, count);
        }

        public override void Write(ReadOnlySpan<char> buffer)
        {
            Reserve(buffer.Length);
            base.Write(buffer);
        }
    }

    private sealed class CloneYamlLimitException : Exception
    {
    }
}
