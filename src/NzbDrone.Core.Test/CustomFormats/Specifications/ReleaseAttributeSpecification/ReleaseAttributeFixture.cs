using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.CustomFormats.Specifications.ReleaseAttributeSpecification
{
    [TestFixture]
    public class ReleaseAttributeFixture : CoreTest<Core.CustomFormats.ReleaseAttributeSpecification>
    {
        [Test]
        public void should_match_dual_audio_release()
        {
            Subject.Value = (int)ReleaseAttribute.DualAudio;

            var info = Parser.Parser.ParseTitle("[Group] Title - 01 [BD 1080p HEVC 10bit FLAC Dual-Audio]");

            Subject.IsSatisfiedBy(new CustomFormatInput { EpisodeInfo = info, Attributes = info.Attributes }).Should().BeTrue();
        }

        [Test]
        public void should_not_match_without_flag()
        {
            Subject.Value = (int)ReleaseAttribute.DualAudio;

            var info = Parser.Parser.ParseTitle("[Group] Title - 01 [BD 1080p HEVC 10bit FLAC]");

            Subject.IsSatisfiedBy(new CustomFormatInput { EpisodeInfo = info, Attributes = info.Attributes }).Should().BeFalse();
        }

        [Test]
        public void should_match_attribute_carried_by_an_episode_file()
        {
            Subject.Value = (int)ReleaseAttribute.Uncensored;

            Subject.IsSatisfiedBy(new CustomFormatInput { Attributes = ReleaseAttribute.Uncensored | ReleaseAttribute.TenBit }).Should().BeTrue();
        }

        [Test]
        public void should_invert_with_negate()
        {
            Subject.Value = (int)ReleaseAttribute.Hevc;
            Subject.Negate = true;

            Subject.IsSatisfiedBy(new CustomFormatInput { Attributes = ReleaseAttribute.Hevc }).Should().BeFalse();
        }

        [Test]
        public void should_be_valid_for_a_single_known_attribute()
        {
            Subject.Value = (int)ReleaseAttribute.Remux;

            Subject.Validate().IsValid.Should().BeTrue();
        }

        [Test]
        public void should_be_invalid_for_none_and_unknown_values()
        {
            Subject.Value = 0;
            Subject.Validate().IsValid.Should().BeFalse();

            Subject.Value = 3;
            Subject.Validate().IsValid.Should().BeFalse();
        }
    }
}
