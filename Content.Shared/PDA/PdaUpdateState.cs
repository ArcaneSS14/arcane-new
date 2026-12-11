using Content.Shared.CartridgeLoader;
using Robust.Shared.Serialization;

namespace Content.Shared.PDA
{
    [Serializable, NetSerializable]
    public sealed class PdaUpdateState : CartridgeLoaderUiState // WTF is this. what. I ... fuck me I just want net entities to work
        // TODO purge this shit
        //AAAAAAAAAAAAAAAA
    {
        public bool FlashlightEnabled;
        public bool HasPen;
        public bool HasPaper; // Arcane
        public bool HasPai;
        public PdaIdInfoText PdaOwnerInfo;
        public string? StationName;
        public bool HasUplink;
        public bool HasJobBoard; // Trauma
        public bool CanPlayMusic;
        public string? Address;
        public bool Landscape; // Arcane

        public PdaUpdateState(
            List<NetEntity> programs,
            NetEntity? activeUI,
            bool flashlightEnabled,
            bool hasPen,
            bool hasPaper, // Arcane
            bool hasPai,
            PdaIdInfoText pdaOwnerInfo,
            string? stationName,
            bool hasUplink = false,
            bool hasJobBoard = false, // Trauma
            bool canPlayMusic = false,
            // Arcane-Edit-Start: Include the physical PDA orientation on initial open
            string? address = null,
            bool landscape = false)
            // Arcane-Edit-End
            : base(programs, activeUI)
        {
            FlashlightEnabled = flashlightEnabled;
            HasPen = hasPen;
            HasPaper = hasPaper; // Arcane
            HasPai = hasPai;
            PdaOwnerInfo = pdaOwnerInfo;
            HasUplink = hasUplink;
            HasJobBoard = hasJobBoard; // Trauma
            CanPlayMusic = canPlayMusic;
            StationName = stationName;
            Address = address;
            Landscape = landscape; // Arcane
        }
    }

    [Serializable, NetSerializable]
    public struct PdaIdInfoText
    {
        public string? ActualOwnerName;
        public string? IdOwner;
        public string? JobTitle;
        public string? StationAlertLevel;
        public Color StationAlertColor;
        public DateTime CurrentDate; // DeltaV - PDA date
    }
}
