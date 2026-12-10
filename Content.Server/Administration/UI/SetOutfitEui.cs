using Content.Server.Administration.Managers;
using Content.Server.EUI;
using Content.Shared.Administration;
using Content.Shared.Eui;
using JetBrains.Annotations;

namespace Content.Server.Administration.UI
{
    [UsedImplicitly]
    public sealed partial class SetOutfitEui : BaseEui
    {
        [Dependency] private IAdminManager _adminManager = default!;
        private readonly NetEntity _target;

        public SetOutfitEui(NetEntity entity)
        {
            _target = entity;
            IoCManager.InjectDependencies(this);
        }

        public override void Opened()
        {
            base.Opened();

            StateDirty();
            _adminManager.OnPermsChanged += AdminManagerOnPermsChanged;
            WatchEditorTarget(); // Arcane
        }

        public override EuiStateBase GetNewState()
        {
            return BuildEditorState(); // Arcane-Edit: target-only snapshot > inventory editor state
        }

        private void AdminManagerOnPermsChanged(AdminPermsChangedEventArgs obj)
        {
            // Arcane-Edit-Start: Match the permission used by the verb and command
            if (obj.Player == Player && !_groups.CanCommand(Player, "setoutfit"))
            // Arcane-Edit-End
            {
                Close();
            }
        }
        // Arcane-Edit-Start: Release the admin permission subscription when the session closes
        public override void Closed()
        {
            _adminManager.OnPermsChanged -= AdminManagerOnPermsChanged;
            _entities.EntityDeleted -= OnEditorTargetDeleted;
            base.Closed();
        }
        // Arcane-Edit-End

    }
}
