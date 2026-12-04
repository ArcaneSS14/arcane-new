using System.Linq;
using Content.Arcane.Common.Sponsors; // Arcane
using Content.Shared.Construction.Prototypes;
using Content.Shared.Preferences;
using Robust.Client;
using Robust.Client.Player;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.Lobby
{
    /// <summary>
    ///     Receives <see cref="PlayerPreferences" /> and <see cref="GameSettings" /> from the server during the initial
    ///     connection.
    ///     Stores preferences on the server through <see cref="SelectCharacter" /> and <see cref="UpdateCharacter" />.
    /// </summary>
    public sealed partial class ClientPreferencesManager : IClientPreferencesManager
    {
        [Dependency] private IClientNetManager _netManager = default!;
        [Dependency] private IBaseClient _baseClient = default!;
        [Dependency] private IPlayerManager _playerManager = default!;

        public event Action? OnServerDataLoaded;

        public GameSettings Settings { get; private set; } = default!;
        public PlayerPreferences Preferences { get; private set; } = default!;
        // Arcane-Start
        private Dictionary<int, Guid> _profileSaveTokens = new();
        private readonly Dictionary<int, (Guid Token, HumanoidCharacterProfile Profile)> _pendingProfileSaves = new();
        private readonly Dictionary<int, (Guid Prior, Guid Confirmed)> _confirmedProfileTokens = new();
        // Arcane-End

        public void Initialize()
        {
            _netManager.RegisterNetMessage<MsgPreferencesAndSettings>(HandlePreferencesAndSettings);
            _netManager.RegisterNetMessage<MsgUpdateCharacter>();
            _netManager.RegisterNetMessage<MsgSelectCharacter>();
            _netManager.RegisterNetMessage<MsgDeleteCharacter>();

            _baseClient.RunLevelChanged += BaseClientOnRunLevelChanged;
        }

        private void BaseClientOnRunLevelChanged(object? sender, RunLevelChangedEventArgs e)
        {
            if (e.NewLevel == ClientRunLevel.Initialize)
            {
                Settings = default!;
                Preferences = default!;
                // Arcane-Start
                _profileSaveTokens.Clear();
                _pendingProfileSaves.Clear();
                _confirmedProfileTokens.Clear();
                // Arcane-End
            }
        }

        public void SelectCharacter(HumanoidCharacterProfile profile)
        {
            SelectCharacter(Preferences.IndexOfCharacter(profile));
        }

        public void SelectCharacter(int slot)
        {
            Preferences = new PlayerPreferences(Preferences.Characters, slot, Preferences.AdminOOCColor, Preferences.ConstructionFavorites);
            var msg = new MsgSelectCharacter
            {
                SelectedCharacterIndex = slot
            };
            _netManager.ClientSendMessage(msg);
        }

        // Arcane-Start
        public Guid GetProfileSaveToken(int slot) => _profileSaveTokens.GetValueOrDefault(slot);
        public bool IsProfileSavePending(int slot) => _pendingProfileSaves.ContainsKey(slot);
        // Arcane-End

        public void UpdateCharacter(HumanoidCharacterProfile profile, int slot, Guid? baselineToken = null) // Arcane-Edit: (profile, slot) > (profile, slot, baselineToken)
        {
            var collection = IoCManager.Instance!;
            profile.EnsureValid(_playerManager.LocalSession!, collection, SponsorPrototypes.Get(_playerManager.LocalSession, collection)); // Arcane-Edit: resolve sponsor prototypes
            var characters = new Dictionary<int, HumanoidCharacterProfile>(Preferences.Characters) {[slot] = profile};
            Preferences = new PlayerPreferences(characters, Preferences.SelectedCharacterIndex, Preferences.AdminOOCColor, Preferences.ConstructionFavorites);
            // Arcane-Start: only advance a draft token once its own previous save was confirmed unchanged
            var token = baselineToken ?? GetProfileSaveToken(slot);
            if (_confirmedProfileTokens.Remove(slot, out var confirmed)
                && token == confirmed.Prior && GetProfileSaveToken(slot) == confirmed.Confirmed)
                token = confirmed.Confirmed;
            _pendingProfileSaves.TryAdd(slot, (token, profile));
            // Arcane-End
            var msg = new MsgUpdateCharacter
            {
                Profile = profile,
                Slot = slot, // Arcane-Edit: final field > followed by BaselineToken
                BaselineToken = token // Arcane
            };
            _netManager.ClientSendMessage(msg);
        }

        public void CreateCharacter(HumanoidCharacterProfile profile)
        {
            var characters = new Dictionary<int, HumanoidCharacterProfile>(Preferences.Characters);
            var lowest = Enumerable.Range(0, Settings.MaxCharacterSlots)
                .Except(characters.Keys)
                .FirstOrNull();

            if (lowest == null)
            {
                throw new InvalidOperationException("Out of character slots!");
            }

            var l = lowest.Value;
            characters.Add(l, profile);
            Preferences = new PlayerPreferences(characters, Preferences.SelectedCharacterIndex, Preferences.AdminOOCColor, Preferences.ConstructionFavorites);

            UpdateCharacter(profile, l);
        }

        public void DeleteCharacter(HumanoidCharacterProfile profile)
        {
            DeleteCharacter(Preferences.IndexOfCharacter(profile));
        }

        public void DeleteCharacter(int slot)
        {
            var characters = Preferences.Characters.Where(p => p.Key != slot);
            Preferences = new PlayerPreferences(characters, Preferences.SelectedCharacterIndex, Preferences.AdminOOCColor, Preferences.ConstructionFavorites);
            // Arcane-Start
            var baselineToken = _profileSaveTokens.GetValueOrDefault(slot);
            _profileSaveTokens.Remove(slot);
            // Arcane-End
            var msg = new MsgDeleteCharacter
            {
                Slot = slot, // Arcane-Edit: final field > followed by BaselineToken
                BaselineToken = baselineToken // Arcane
            };
            _netManager.ClientSendMessage(msg);
        }

        public void UpdateConstructionFavorites(List<ProtoId<ConstructionPrototype>> favorites)
        {
            Preferences = new PlayerPreferences(Preferences.Characters, Preferences.SelectedCharacterIndex, Preferences.AdminOOCColor, favorites);
            var msg = new MsgUpdateConstructionFavorites
            {
                Favorites = favorites
            };
            _netManager.ClientSendMessage(msg);
        }

        private void HandlePreferencesAndSettings(MsgPreferencesAndSettings message)
        {
            Preferences = message.Preferences;
            Settings = message.Settings;
            // Arcane-Start
            _profileSaveTokens = message.ProfileSaveTokens;
            var slot = message.AcknowledgedProfileSlot;
            if (_pendingProfileSaves.Remove(slot, out var request) && message.AcknowledgedProfileSaved
                && Preferences.Characters.TryGetValue(slot, out var saved) && saved.MemberwiseEquals(request.Profile))
                _confirmedProfileTokens[slot] = (request.Token, GetProfileSaveToken(slot));
            // Arcane-End

            OnServerDataLoaded?.Invoke();
        }
    }
}
