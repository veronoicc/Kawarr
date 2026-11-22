using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.ParserTests
{
    [TestFixture]
    public class AnimeReleaseAttributeParserFixture : CoreTest
    {
        [TestCase("[Group] Title - 01 [BD 1080p HEVC 10bit FLAC Dual-Audio]", "Group", ReleaseAttribute.DualAudio | ReleaseAttribute.TenBit | ReleaseAttribute.Hevc | ReleaseAttribute.Fansub)]
        [TestCase("[Group] Title - 01 (Hi10)", "Group", ReleaseAttribute.TenBit)]
        [TestCase("[Group] Title - 01 [Multi-Subs]", "Group", ReleaseAttribute.MultiSubs)]
        [TestCase("Title.S01E05.1080p.CR.WEB-DL.AAC2.0.H.264-VARYG", "VARYG", ReleaseAttribute.OfficialSubs | ReleaseAttribute.WebService)]
        [TestCase("[Group] Title - 05 [English Dub]", "Group", ReleaseAttribute.DubOnly | ReleaseAttribute.EnglishAudio)]
        [TestCase("[Group] Title (Uncensored) - 03", "Group", ReleaseAttribute.Uncensored)]
        [TestCase("[Group] Title - 05 [Hardsub]", "Group", ReleaseAttribute.Hardsubs)]
        [TestCase("[Group] Title [Batch] (mini)", "Group", ReleaseAttribute.Batch | ReleaseAttribute.MiniEncode)]
        [TestCase("Title.S01.1080p.BluRay.REMUX.AVC.FLAC-Group", "Group", ReleaseAttribute.Remux)]
        public void should_parse_attributes(string title, string group, ReleaseAttribute expected)
        {
            AnimeReleaseAttributeParser.Parse(title, group).HasFlag(expected).Should().BeTrue();
        }

        [TestCase("Title.S01E05.1080p.CR.WEB-DL.AAC2.0.H.264-VARYG", "VARYG", ReleaseAttribute.Fansub | ReleaseAttribute.Hevc | ReleaseAttribute.TenBit | ReleaseAttribute.DualAudio)]
        [TestCase("[Group] Title - 05 [English Dub]", "Group", ReleaseAttribute.DualAudio)]
        [TestCase("[Group] Title - 05 [Hardsub]", "Group", ReleaseAttribute.Softsubs)]
        [TestCase("[Group] Title (Uncensored) - 03", "Group", ReleaseAttribute.Censored)]
        [TestCase("86 - 05 [SubsPlease]", "SubsPlease", ReleaseAttribute.Batch)]
        public void should_not_parse_attributes(string title, string group, ReleaseAttribute unexpected)
        {
            (AnimeReleaseAttributeParser.Parse(title, group) & unexpected).Should().Be(ReleaseAttribute.None);
        }

        [Test]
        public void should_parse_batch_from_range()
        {
            AnimeReleaseAttributeParser.Parse("[Group] Title - 01-12 [1080p]", "Group").Should().HaveFlag(ReleaseAttribute.Batch);
        }

        [Test]
        public void should_expose_attributes_on_parsed_episode_info()
        {
            var info = Parser.Parser.ParseTitle("[Group] Series Title - 01 [1080p Dual-Audio HEVC]");

            info.Attributes.Should().HaveFlag(ReleaseAttribute.DualAudio | ReleaseAttribute.Hevc);
        }

        [Test]
        public void should_start_flags_at_bit_zero()
        {
            ((long)ReleaseAttribute.DualAudio).Should().Be(1L);
            ((long)ReleaseAttribute.WebService).Should().Be(1L << 20);
        }
    }
}
