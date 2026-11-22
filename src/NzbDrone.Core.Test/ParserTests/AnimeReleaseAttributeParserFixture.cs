using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.ParserTests
{
    [TestFixture]
    public class AnimeReleaseAttributeParserFixture : CoreTest
    {
        private const ReleaseAttribute Group = ReleaseAttribute.Fansub | ReleaseAttribute.Softsubs;

        [TestCase("[Group] Title - 01 [BD 1080p HEVC 10bit FLAC Dual-Audio]", "Group", ReleaseAttribute.DualAudio | ReleaseAttribute.TenBit | ReleaseAttribute.Hevc | Group)]
        [TestCase("[Group] Title - 01 (Hi10)", "Group", ReleaseAttribute.TenBit | Group)]
        [TestCase("[Group] Title - 01 [Multi-Subs]", "Group", ReleaseAttribute.MultiSubs | Group)]
        [TestCase("Title.S01E05.1080p.CR.WEB-DL.AAC2.0.H.264-VARYG", "VARYG", ReleaseAttribute.OfficialSubs | ReleaseAttribute.WebService | ReleaseAttribute.Softsubs)]
        [TestCase("[Group] Title - 05 [English Dub]", "Group", ReleaseAttribute.DubOnly | ReleaseAttribute.EnglishAudio | Group)]
        [TestCase("[Group] Title - 05 [Dual Audio][English Dub]", "Group", ReleaseAttribute.DualAudio | ReleaseAttribute.EnglishAudio | Group)]
        [TestCase("[Group] Title (Uncensored) - 03", "Group", ReleaseAttribute.Uncensored | Group)]
        [TestCase("[Group] Title - 05 [Hardsub]", "Group", ReleaseAttribute.Hardsubs | ReleaseAttribute.Fansub)]
        [TestCase("[Group] Title - 05 [Softsubs]", "Group", Group)]
        [TestCase("[Group] Title [Batch] (mini)", "Group", ReleaseAttribute.Batch | ReleaseAttribute.MiniEncode | Group)]
        [TestCase("[Group] Title - 01-12 [1080p]", "Group", ReleaseAttribute.Batch | Group)]
        [TestCase("[Group] 009-1 - 01", "Group", Group)]
        [TestCase("86 - 05 [SubsPlease]", "SubsPlease", ReleaseAttribute.None)]
        [TestCase("Title.S01.1080p.BluRay.REMUX.AVC.FLAC-Group", "Group", ReleaseAttribute.Remux)]
        [TestCase("Title - 01 (CR 1080p) [Group]", "Group", ReleaseAttribute.OfficialSubs | ReleaseAttribute.WebService | ReleaseAttribute.Softsubs)]
        [TestCase("[CR] Title - 01 [1080p]", "CR", Group)]
        [TestCase("[Ohys-Raws] Title - 01 (TX 1280x720 x264 AAC)", "Ohys-Raws", ReleaseAttribute.None)]
        public void should_parse_exact_attributes(string title, string group, ReleaseAttribute expected)
        {
            AnimeReleaseAttributeParser.Parse(title, group).Should().Be(expected);
        }

        [Test]
        public void should_start_flags_at_bit_zero()
        {
            ((long)ReleaseAttribute.DualAudio).Should().Be(1L);
            ((long)ReleaseAttribute.WebService).Should().Be(1L << 20);
        }

        [Test]
        public void should_expose_attributes_on_parsed_episode_info()
        {
            var info = Parser.Parser.ParseTitle("[Group] Series Title - 01 [1080p Dual-Audio HEVC]");

            info.Attributes.Should().Be(ReleaseAttribute.DualAudio | ReleaseAttribute.Hevc | Group);
        }

        [Test]
        public void should_add_batch_for_full_season_multi_season_and_absolute_range()
        {
            new ParsedEpisodeInfo { ReleaseTitle = "Title", FullSeason = true }.Attributes.Should().HaveFlag(ReleaseAttribute.Batch);
            new ParsedEpisodeInfo { ReleaseTitle = "Title", SeasonNumbers = [1, 2] }.Attributes.Should().HaveFlag(ReleaseAttribute.Batch);
            new ParsedEpisodeInfo { ReleaseTitle = "Title", AbsoluteEpisodeNumbers = [1, 2, 3] }.Attributes.Should().HaveFlag(ReleaseAttribute.Batch);
            new ParsedEpisodeInfo { ReleaseTitle = "Title", AbsoluteEpisodeNumbers = [1] }.Attributes.Should().NotHaveFlag(ReleaseAttribute.Batch);
        }
    }
}
