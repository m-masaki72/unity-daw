using NUnit.Framework;
using UniDAW.Composer;
using Object = UnityEngine.Object;

namespace UniDAW.Tests
{
    /// <summary>チャンネルの役割（自動の決め方・音源構成の変更・伴奏生成と Claude 提案での使い方）。</summary>
    public class TrackRoleTests
    {
        [Test]
        public void AutoRoles_FollowChannelKind()
        {
            var s = Song.CreateDefault(16);
            s.Validate();
            Assert.AreEqual(s.Channels, s.roles.Count);
            Assert.AreEqual(TrackRole.Melody, s.Role(0));
            Assert.AreEqual(TrackRole.Sub, s.Role(1));
            Assert.AreEqual(TrackRole.Bass, s.Role(2));
            Assert.AreEqual(TrackRole.Rhythm, s.Role(3));

            s.SetChips(ChipBase.GameBoy, false, ChipExpansion.None, 0);
            Assert.AreEqual(TrackRole.Bass, s.Role(2), "GB の波形チャンネルもベース");
            s.SetChips(ChipBase.Famicom, true, ChipExpansion.Vrc6, 0);
            Assert.AreEqual(TrackRole.Rhythm, s.Role(4), "DPCM");
            Assert.AreEqual(TrackRole.Accomp, s.Role(5), "拡張音源");
            Object.DestroyImmediate(s);
        }

        [Test]
        public void SetChips_RolesStayWithTheirChannel()
        {
            var s = Song.CreateDefault(16);
            s.Validate();
            s.roles[3] = TrackRole.Melody;
            s.SetChips(ChipBase.Famicom, true, ChipExpansion.Vrc6, 0);
            Assert.AreEqual(s.Channels, s.roles.Count);
            Assert.AreEqual(TrackRole.Melody, s.roles[3]);
            s.roles[s.Channels - 1] = TrackRole.Bass;
            s.SetChips(ChipBase.Famicom, false, ChipExpansion.None, 0);
            Assert.AreEqual(Song.BaseChannels, s.roles.Count);
            Assert.AreEqual(TrackRole.Melody, s.roles[3]);
            Object.DestroyImmediate(s);
        }

        [Test]
        public void FindRole_PrefersAssignedAndSkipsUnpitched()
        {
            var s = Song.CreateDefault(16);
            s.Validate();
            s.roles[0] = TrackRole.Bass;
            s.roles[2] = TrackRole.Melody;
            s.roles[3] = TrackRole.Bass; // ノイズは音程がないのでベースとしては選ばない
            Assert.AreEqual(0, s.FindRole(TrackRole.Bass, pitched: true));
            Assert.AreEqual(2, s.FindRole(TrackRole.Melody));
            Assert.AreEqual(-1, s.FindRole(TrackRole.Rhythm, ChannelKind.Noise));
            Assert.AreEqual(0, AssistCommands.BassChannel(s));
            Assert.AreEqual(1, AssistCommands.ChordChannel(s), "伴奏が無ければサブ");
            Assert.AreEqual(-1, AssistCommands.DrumChannel(s));
            Object.DestroyImmediate(s);
        }

        [Test]
        public void ClaudePrompt_DescribesRoles()
        {
            var s = Song.CreateDefault(16);
            s.Validate();
            s.roles[1] = TrackRole.Accomp;
            string text = ClaudePrompt.ChipSection(s);
            StringAssert.Contains("role: backing", text);
            StringAssert.Contains("role: lead melody", text);
            Object.DestroyImmediate(s);
        }
    }
}
