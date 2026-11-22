using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.DecisionEngineTests
{
    [TestFixture]
    public class AudioPreferenceSpecificationFixture : CoreTest<AudioPreferenceSpecification>
    {
        private const string Plain = "[Group] Title - 01 [1080p]";
        private const string Dub = "[Group] Title - 01 [English Dub]";
        private const string Dual = "[Group] Title - 01 [Dual-Audio]";
        private const string Multi = "[Group] Title - 01 [Multi-Audio]";
        private const string EnglishAudio = "[Group] Title - 01 [English Audio]";
        private const string JapaneseAudio = "[Group] Title - 01 [Japanese Audio]";

        [TestCase(AudioPreference.Default, Plain, true)]
        [TestCase(AudioPreference.Default, Dub, true)]
        [TestCase(AudioPreference.Original, Plain, true)]
        [TestCase(AudioPreference.Original, Dual, true)]
        [TestCase(AudioPreference.Original, Dub, false)]
        [TestCase(AudioPreference.Dub, Plain, false)]
        [TestCase(AudioPreference.Dub, JapaneseAudio, false)]
        [TestCase(AudioPreference.Dub, EnglishAudio, true)]
        [TestCase(AudioPreference.Dub, Dual, true)]
        [TestCase(AudioPreference.Dub, Multi, true)]
        [TestCase(AudioPreference.Dub, Dub, true)]
        [TestCase(AudioPreference.DualAudio, Plain, false)]
        [TestCase(AudioPreference.DualAudio, Dub, false)]
        [TestCase(AudioPreference.DualAudio, EnglishAudio, false)]
        [TestCase(AudioPreference.DualAudio, Dual, true)]
        [TestCase(AudioPreference.DualAudio, Multi, true)]
        public void should_apply_audio_preference(AudioPreference preference, string title, bool accepted)
        {
            var remoteEpisode = new RemoteEpisode
            {
                Series = new Series { AudioPreference = preference },
                ParsedEpisodeInfo = new ParsedEpisodeInfo { ReleaseTitle = title }
            };

            Subject.IsSatisfiedBy(remoteEpisode, new()).Accepted.Should().Be(accepted);
        }
    }
}
