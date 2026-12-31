# Entity Cloner для Space Station 14 (Arcane / Trauma fork)

Предмет `EntityCloner` — **«дубликатор»** в игре (русская локализация). В спаун-меню он отображается как **«дубликатор [ADMIN]»**: за это отвечает поле `suffix: ADMIN`, которое движок показывает только в меню спавна и не добавляет к имени в игре.

Использовать предмет и команду могут только администраторы с флагом `Spawn`: взаимодействие с дубликатором проверяет `IAdminManager.HasAdminFlag(user, AdminFlags.Spawn)`, а команда `cloneitem` помечена `[AdminCommand(AdminFlags.Spawn)]`.

При использовании на другом предмете создаёт его копию с новым `EntityUid`. Повторное использование ограничено компонентом `UseDelay` (в прототипе 1 секунда): система проверяет задержку и запускает её через `UseDelaySystem` после успешного клонирования.

Клонирование идёт через встроенную сериализацию сущности RobustToolbox: цель вместе с дочерними сущностями (содержимым контейнеров) сохраняется в YAML в памяти через `EntitySerializer` напрямую (без `MapLoaderSystem.TrySaveEntity`, который поднимает глобальный `BeforeSerializationEvent` для всей карты и запускает хуки сохранения карты) и загружается как новая сущность через `MapLoaderSystem.TryLoadEntity`. Используется `MissingEntityBehaviour.Ignore`: внешние ссылки на сущности вне дерева цели сохраняются как `invalid` и не подтягивают в граф сущности из null-space (например, `MindBase`); перед загрузкой фактический набор `serializer.EntityData` сверяется с проверенным Transform-поддеревом цели. Поэтому переносятся сериализуемые компоненты, включая добавленные в рантайме (например, через VV), и изменённые поля с `[DataField]`. Компоненты, исключённые из YAML через `[UnsavedComponent]` (например, `SoftCritSlowdownSuppressedComponent`), не сохраняются и в копию не попадают.

## Внешние регистрации и уникальные ключи

`MapLoaderSystem.TryLoadEntity` создаёт сущности в null-space через `InitializeEntity`/`StartEntity` и **не поднимает `MapInitEvent`**. Поэтому всё, что обычно регистрируется в серверных реестрах в `MapInit`, для клона нужно либо безопасно переинициализировать точечно, либо запрещать клонирование до загрузки. Сейчас после загрузки клона (обход его Transform-поддерева в `ReinitializeCloneRegistrations`) точечно переинициализируются:

- `DeviceNetworkComponent` — сбрасываются `Address` и `CustomAddress`, частоты при необходимости берутся из `ReceiveFrequencyId`/`TransmitFrequencyId`, после чего при `AutoConnect` вызывается `DeviceNetworkSystem.ConnectDevice`. Клон получает новый случайный адрес в своей сети; оригинал сохраняет свой адрес и регистрацию, а удаление клона (`OnNetworkShutdown` → `DeviceNet.Remove`) снимает только адрес клона. Настроенный вручную `CustomAddress` клону не переносится. Внешние ссылки в `DeviceLists`/`Configurators` при сериализации становятся `invalid` и игнорируются (`OnNetworkShutdown` пропускает несуществующие сущности), а ссылки внутри клонируемого поддерева сохраняют соответствие. Одноразовый `MapInitEvent` целиком не повторяется.
- `NetworkConfiguratorComponent` — после выдачи новых адресов всем устройствам клона сохранённые устройства пересобираются через `NetworkConfiguratorSystem.RefreshSavedDeviceAddresses`: строковые ключи `Devices` заменяются на актуальные адреса устройств клона, а записи на отсутствующие/внешние устройства удаляются. Иначе после клонирования контейнера с конфигуратором и устройством в списке оставался бы старый адрес оригинала, а добавление оригинального устройства в клон-конфигуратор падало бы с `ArgumentException` из-за дубликата ключа.
- `NameIdentifierComponent` — клону выделяется новый идентификатор из пула (`NameIdentifierSystem.GenerateUniqueNameModifier`) и обновляется `FullIdentifier`; при удалении клона в пул не возвращается идентификатор, всё ещё занятый оригиналом.
- `PdaMessengerIdComponent` — клону личной карты назначается новый `UserId` через `PdaMessengerCartridgeSystem.AssignFreshId`, чтобы копия не выдавала себя за карту оригинала.

Остальные компоненты с одноразовой логикой `MapInit` не переинициализируются повторно; переносятся только их сериализуемые `[DataField]`-данные, а внешние ссылки и рантайм-состояние не сохраняются. Если появится новый серверный реестр с уникальными ключами, для него нужно добавить явную обработку в `ReinitializeCloneRegistrations` или отказ до загрузки в `TryCollectCloneGraph`.

## Важно

Одного `loadprototype` недостаточно: команда загружает только YAML-прототипы и не добавляет C#-код. Чтобы предмет и команда работали, сервер должен быть собран с файлами из `Content.Arcane.Server/EntityCloner/`. Для локализации также нужны FTL-файлы из `Resources/Locale/en-US/_Arcane/entity-cloner.ftl` и `Resources/Locale/ru-RU/_Arcane/entity-cloner.ftl`.

## Состав

| Путь | Что это |
| --- | --- |
| `Content.Arcane.Server/EntityCloner/Components/EntityClonerComponent.cs` | компонент `EntityCloner` (`deleteOriginal`, `deleteSelf`) |
| `Content.Arcane.Server/EntityCloner/EntityClonerSystem.cs` | серверная система клонирования и переинициализации регистраций клона |
| `Content.Arcane.Server/EntityCloner/EntityClonerCommand.cs` | админ-команда `cloneitem` |
| `Resources/Prototypes/_Arcane/Entities/Objects/Specific/entity_cloner.yml` | прототип предмета `EntityCloner` (английские `name`/`description`, `suffix: ADMIN`) |
| `Resources/Locale/en-US/_Arcane/entity-cloner.ftl` | английские сообщения предмета и команды |
| `Resources/Locale/ru-RU/_Arcane/entity-cloner.ftl` | русские сообщения, имя `дубликатор` и описание (`ent-EntityCloner`) |

## Установка в форк Arcane / Trauma

Файлы уже лежат в форке по нужным путям внутри Arcane-модуля (`Content.Arcane.Server` и `Resources/**/_Arcane/**`) — достаточно пересобрать сервер. Клиентскую часть менять не нужно: клиент игнорирует неизвестный ему серверный компонент `EntityCloner`.

API сверен с `ArcaneSS14/arcane-new` (движок `Trauma-Station/QuietToolbox`, коммит сабмодуля `ac81628b9be0f6656d3abb6f744ebf391bfff059`, 29.12.2026): используются `EntitySerializer` (`SerializeEntityRecursive`, `Write`, `EntityData`) с `MissingEntityBehaviour.Ignore` и записью YAML через `YamlDocument`/`YamlStream`/`YamlMappingFix` с ограничивающим `TextWriter`, `MapLoaderSystem.TryLoadEntity`, `SharedTransformSystem.GetMoverCoordinates` / `SetCoordinates` (в команде — через `IEntityManager.System<SharedTransformSystem>()`), `UseDelaySystem.IsDelayed` / `TryResetDelay`, `IAdminManager.HasAdminFlag`, `TransformComponent.ChildEnumerator`, `AdminCommand(AdminFlags.Spawn)`, поле `suffix` у `EntityPrototype`, `DeviceNetworkSystem.ConnectDevice`, `NetworkConfiguratorSystem.RefreshSavedDeviceAddresses`, `NameIdentifierSystem.GenerateUniqueNameModifier`, `NameModifierSystem.RefreshNameModifiers` и `PdaMessengerCartridgeSystem.AssignFreshId`.

## Локализация

Английские `name` и `description` заданы в YAML как исходные значения. Русские переводы лежат в `Resources/Locale/ru-RU/_Arcane/entity-cloner.ftl`: `ent-EntityCloner = дубликатор` и `.desc`. Тексты попапов, описание команды, справка и сообщения `cloneitem` вынесены в ключи локализации в `en-US` и `ru-RU` (`entity-cloner-*`, `cmd-cloneitem-*`) и выводятся через `Loc.GetString`.

## Загрузка прототипа через `loadprototype` (для ГМ)

Нужна уже собранная сборка сервера с C#-кодом выше.

1. В консоли клиента (клавиша `` ` `` / `~`) выполнить `loadprototype` без аргументов.
2. В открывшемся окне выбрать `Resources/Prototypes/_Arcane/Entities/Objects/Specific/entity_cloner.yml`.
3. Сервер загрузит прототип и разошлёт его всем клиентам; в логе будет `Loaded adminbus prototype data.`
4. В спаун-меню ищи `дубликатор [ADMIN]` (ID `EntityCloner`) и применяй на нужном предмете.

Прототипы, загруженные через `loadprototype`, живут до перезапуска сервера. Спрайт используется стоковый (`Objects/Tools/hand_labeler.rsi`), поэтому загружать ресурсы не нужно.

## Админ-команда `cloneitem`

Доступна админам с флагом `Spawn`; выполняется из консоли клиента (клавиша `` ` `` / `~`):

- `cloneitem <uid>` — клонировать сущность с указанным UID (NetEntity) и положить клон у ног персонажа.

Команда `clone` в Arcane уже занята Toolshed-командой клонирования гуманоидов (`clone humanoidappearance`, `clone comps`, `clone equipment`, `clone implants`, `clone storage`), поэтому наша команда называется `cloneitem`, чтобы не переопределять существующую.

Для работы команды сервер должен быть собран с `EntityClonerCommand.cs`.

## Настройки

В `entity_cloner.yml` в блок `EntityCloner` можно добавить:

```yaml
  - type: EntityCloner
    deleteOriginal: true   # удалить исходный предмет после клонирования
    deleteSelf: true       # удалить сам копир после использования
```

## Ограничения

- Не клонируются карты, сетки и сущности с `MindContainerComponent` (игроки/мобы). Проверка рекурсивная: контейнеры (шкафы, ящики) с такими сущностями внутри тоже клонировать нельзя, так как `EntitySerializer.SerializeEntityRecursive` сохраняет всё дерево дочерних сущностей.
- Лимиты графа: не более 256 сущностей (цель и её Transform-потомки), глубина вложенности не более 32 уровней (корень — уровень 0), размер YAML не более 1 МиБ (1 048 576 символов). Лимит YAML контролируется прямо при записи (`LimitedStringWriter` прерывает сериализацию при превышении, не собирая строку целиком). При превышении клонирование отклоняется; лимиты применяются и к предмету, и к команде `cloneitem`.
- Внешние ссылки на сущности вне дерева цели при сериализации заменяются на `invalid` и не подтягивают эти сущности в клон (`MissingEntityBehaviour.Ignore`); после сериализации проверяется, что `serializer.EntityData` содержит только сущности из проверенного поддерева. Внешние ссылки внутри компонентов (например, членство в списках устройств или привязка к станции) в клоне не сохраняются.
- Неудачная загрузка или переинициализация клона перехватывается в `TryClone`, частично созданный клон удаляется, метод возвращает `false`.
- Не переносятся компоненты с `[UnsavedComponent]` и поля, не участвующие в сериализации (обычные приватные поля без `[DataField]`, рантайм-регистрации и кэши).
- Клон всегда получает новый `EntityUid`; prototype-ID остаётся как у оригинала. Сетевое устройство клона получает новый адрес, даже если у оригинала был настроен `CustomAddress`.
- Спрайт `hand_labeler.rsi` — временная заглушка; для своего спрайта добавьте `.rsi` в `Resources/Textures` и поменяйте `Sprite`/`Item`.
