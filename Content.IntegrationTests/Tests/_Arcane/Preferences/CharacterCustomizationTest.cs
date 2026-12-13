using System.Linq;
using Content.Client.Lobby;
using Content.Client.Humanoid;
using Content.Client._Arcane.Humanoid.HairPaint;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Robust.Shared.Graphics.RSI;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.IntegrationTests.Tests._Arcane.Preferences;

[TestFixture]
public sealed partial class CharacterCustomizationTest : GameTest
{
    [Test]
    [PairConfig(nameof(ConcurrencyLobby))]
    public async Task HairPaintAndResetSurviveProfileSave()
    {
        var prefs = Client.Resolve<IClientPreferencesManager>();
        var db = Server.Resolve<IServerDbManager>();
        var manager = (ServerPreferencesManager) Server.Resolve<IServerPreferencesManager>();
        var user = Client.User!.Value;
        const HumanoidVisualLayers hair = HumanoidVisualLayers.Hair;
        var source = new HairPaintSource(new Vector2i(1, 1),
            [[new Rgba32(0, 0, 255, 255)]], Color.Red);
        var paint = MarkingPixelPaint.Encode(new Dictionary<ushort, Color> { [0] = Color.Green });
        foreach (var (initial, expected) in new[] { (true, (string?) null), (false, paint), (false, null) })
        {
            await Client.WaitAssertion(() =>
            {
                var previous = prefs.Preferences.Characters[0];
                HumanoidCharacterProfile profile;
                if (initial)
                {
                    profile = HumanoidCharacterProfile.DefaultWithSpecies();
                    profile.Name = previous.Name;
                    profile.Customization.HairGradientEnabled = true;
                    profile.Customization.HairGradientColors = [Color.Red, Color.Blue];
                    profile.Appearance.Markings["Head"] = new()
                    {
                        [hair] = [new Marking("HumanHairLong", [Color.White])],
                    };
                }
                else
                {
                    var model = new MarkingsViewModel { Markings = previous.Appearance.Markings };
                    var layer = model.Markings["Head"][hair];
                    var marking = layer.Single();
                    var draft = new HairPaintDraft(source, Color.White, marking.PixelPaint, MarkingPixelPaint.MaxPixels);
                    if (expected == null)
                        Assert.That(draft.Reset(), Is.True);
                    else
                    {
                        draft.BeginStroke();
                        Assert.That(draft.DrawLine(RsiDirection.South, default, default, Color.Green), Is.True);
                        draft.EndStroke();
                    }
                    layer[0] = marking with { PixelPaint = MarkingPixelPaint.Encode(draft.Colors) };
                    profile = previous.WithCharacterAppearance(previous.Appearance.WithMarkings(model.Markings));
                    Assert.That(layer[0].PixelPaint, Is.EqualTo(expected));
                    Assert.That(draft.Pixel(RsiDirection.South, 0, 0), Is.EqualTo(expected == null ? Color.Blue : Color.Green));
                }

                Assert.That(previous.MemberwiseEquals(profile), Is.False);
                prefs.UpdateCharacter(profile, 0);
            });
            await Pair.RunTicksSync(10);
            await PoolManager.WaitUntil(Client, () => !prefs.IsProfileSavePending(0));
            var stored = (await db.GetPlayerPreferencesAsync(user, default))!.Profiles.Single(p => p.Slot == 0);
            foreach (var saved in new[] { prefs.Preferences.Characters[0], manager.ConvertProfiles(stored) })
            {
                Assert.That(saved.Appearance.Markings["Head"][hair].Single().PixelPaint, Is.EqualTo(expected));
                Assert.That(saved.Customization.HairGradientEnabled, Is.True);
                Assert.That(saved.Customization.HairGradientColors, Is.EqualTo(new[] { Color.Red, Color.Blue }));
            }
        }
    }
}
