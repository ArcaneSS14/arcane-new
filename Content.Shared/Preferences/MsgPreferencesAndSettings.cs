using System.IO;
using Lidgren.Network;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared.Preferences
{
    /// <summary>
    /// The server sends this before the client joins the lobby.
    /// </summary>
    public sealed class MsgPreferencesAndSettings : NetMessage
    {
        public override MsgGroups MsgGroup => MsgGroups.Command;

        public PlayerPreferences Preferences = default!;
        public GameSettings Settings = default!;
        // Arcane-Start
        public Dictionary<int, Guid> ProfileSaveTokens = new();
        public int AcknowledgedProfileSlot = -1;
        public bool AcknowledgedProfileSaved;
        // Arcane-End

        public override void ReadFromBuffer(NetIncomingMessage buffer, IRobustSerializer serializer)
        {
            var length = buffer.ReadVariableInt32();
            buffer.AssertAtLeastSize(length);

            using (var stream = new MemoryStream())
            {
                buffer.ReadAlignedMemory(stream, length);
                serializer.DeserializeDirect(stream, out Preferences);
            }

            length = buffer.ReadVariableInt32();
            buffer.AssertAtLeastSize(length);
            using (var stream = new MemoryStream())
            {
                buffer.ReadAlignedMemory(stream, length);
                serializer.DeserializeDirect(stream, out Settings);
            }
            // Arcane-Start
            ProfileSaveTokens.Clear();
            var tokenCount = buffer.ReadInt32();
            for (var i = 0; i < tokenCount; i++)
                ProfileSaveTokens.Add(buffer.ReadInt32(), new Guid(buffer.ReadBytes(16)));
            AcknowledgedProfileSlot = buffer.ReadInt32();
            AcknowledgedProfileSaved = buffer.ReadBoolean();
            // Arcane-End
        }

        public override void WriteToBuffer(NetOutgoingMessage buffer, IRobustSerializer serializer)
        {
            using (var stream = new MemoryStream())
            {
                serializer.SerializeDirect(stream, Preferences);
                buffer.WriteVariableInt32((int) stream.Length);
                stream.TryGetBuffer(out var segment);
                buffer.Write(segment);
            }

            using (var stream = new MemoryStream())
            {
                serializer.SerializeDirect(stream, Settings);
                buffer.WriteVariableInt32((int) stream.Length);
                stream.TryGetBuffer(out var segment);
                buffer.Write(segment);
            }
            // Arcane-Start
            buffer.Write(ProfileSaveTokens.Count);
            foreach (var (slot, token) in ProfileSaveTokens)
            {
                buffer.Write(slot);
                buffer.Write(token.ToByteArray());
            }
            buffer.Write(AcknowledgedProfileSlot);
            buffer.Write(AcknowledgedProfileSaved);
            // Arcane-End
        }
    }
}
