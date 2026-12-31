namespace Content.Shared.Speech
{
    public sealed class SpeakAttemptEvent : CancellableEntityEventArgs
    {
        // Arcane-Edit-Start: Permit side-effect-free speech eligibility checks.
        public SpeakAttemptEvent(EntityUid uid, bool quiet = false)
        {
            Uid = uid;
            Quiet = quiet;
        }

        public EntityUid Uid { get; }

        /// <summary>
        /// This is a permission probe, not an actual attempt. Subscribers must not
        /// show denial popups or consume a one-shot permission when set.
        /// </summary>
        public bool Quiet { get; }
        // Arcane-Edit-End
    }
}
