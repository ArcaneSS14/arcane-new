// Arcane-Start
using System.Net;
using System.Net.Sockets;
using Content.Arcane.Client.TTS;
using Content.Arcane.Common.CCVar;
using Content.Arcane.Server.TTS;
using Content.Arcane.Shared.TTS;
using Content.Shared.TTS;
using Robust.Client.UserInterface;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Serilog.Events;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed class TtsRuntimeTest : GameTest
{
    private static readonly EntProtoId Speaker = "MobHuman";
    private static readonly ProtoId<TTSVoicePrototype> OriginalVoice = "Gman";
    private static readonly ProtoId<TTSVoicePrototype> SelectedVoice = "Glados";

    [Test]
    public async Task VoiceSelectionRequiresAnOpenMenuAndAnAllowedVoice()
    {
        var map = await Pair.CreateTestMap();
        EntityUid speaker = default;
        EntityUid? previousAttachment = null;
        try
        {
            await Server.WaitPost(() =>
            {
                previousAttachment = ServerSession!.AttachedEntity;
                speaker = SSpawnAtPosition(Speaker.Id, map.GridCoords);
                SEntMan.EnsureComponent<TTSComponent>(speaker).VoicePrototype = OriginalVoice;
                Server.PlayerMan.SetAttachedEntity(ServerSession, speaker);
            });
            await Pair.RunUntilSynced();

            await Client.WaitPost(() => Client.System<TTSVoiceChangeSystem>().SendSelectedVoice(SelectedVoice));
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() => Assert.That(SComp<TTSComponent>(speaker).VoicePrototype, Is.EqualTo(OriginalVoice)));

            await Server.WaitPost(() =>
            {
                var open = new TTSVoiceChangeOpenMenuEvent { Performer = speaker };
                SEntMan.EventBus.RaiseEvent(EventSource.Local, open);
            });
            await Pair.RunUntilSynced();
            await Client.WaitPost(() => Client.System<TTSVoiceChangeSystem>().SendSelectedVoice(OriginalVoice));
            await Pair.RunUntilSynced();
            await Client.WaitPost(() => Client.System<TTSVoiceChangeSystem>().SendSelectedVoice(SelectedVoice));
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() => Assert.That(SComp<TTSComponent>(speaker).VoicePrototype, Is.EqualTo(OriginalVoice),
                "A rejected choice consumes the pending menu."));

            await Server.WaitPost(() =>
            {
                var open = new TTSVoiceChangeOpenMenuEvent { Performer = speaker };
                SEntMan.EventBus.RaiseEvent(EventSource.Local, open);
            });
            await Pair.RunUntilSynced();
            await Client.WaitPost(() => Client.System<TTSVoiceChangeSystem>().SendSelectedVoice(SelectedVoice));
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() => Assert.That(SComp<TTSComponent>(speaker).VoicePrototype, Is.EqualTo(SelectedVoice)));
        }
        finally
        {
            await Client.WaitPost(() => Client.ResolveDependency<IUserInterfaceManager>()
                .GetUIController<TTSVoiceChangeUIController>().CloseWindow());
            await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(ServerSession!, previousAttachment));
        }
    }
}
// Arcane-End
