using System.Collections.Generic;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.MediaInfo;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.DecisionEngineTests
{
    [TestFixture]
    public class DubUpgradeHelperFixture
    {
        private static EpisodeFile File(params string[] languages)
        {
            return new EpisodeFile
            {
                MediaInfo = new MediaInfoModel
                {
                    AudioStreams = new List<MediaInfoAudioStreamModel>(System.Array.ConvertAll(languages, l => new MediaInfoAudioStreamModel { Language = l }))
                }
            };
        }

        [TestCase("jpn", AudioPreference.Dub, true)]
        [TestCase("ja", AudioPreference.DualAudio, true)]
        [TestCase("jpn", AudioPreference.Default, false)]
        [TestCase("jpn", AudioPreference.Original, false)]
        [TestCase("und", AudioPreference.Dub, false)]
        [TestCase("", AudioPreference.Dub, false)]
        [TestCase("eng", AudioPreference.Dub, false)]
        [TestCase("English", AudioPreference.Dub, false)]
        public void should_decide_by_tagged_audio_language(string language, AudioPreference preference, bool expected)
        {
            var series = new Series { AudioPreference = preference };

            DubUpgradeHelper.IsDubUpgrade(series, File(language), ReleaseAttribute.DubOnly).Should().Be(expected);
        }

        [Test]
        public void should_not_upgrade_when_any_stream_is_english()
        {
            DubUpgradeHelper.IsDubUpgrade(new Series { AudioPreference = AudioPreference.Dub }, File("jpn", "eng"), ReleaseAttribute.DualAudio).Should().BeFalse();
        }

        [Test]
        public void should_not_upgrade_without_media_info()
        {
            DubUpgradeHelper.IsDubUpgrade(new Series { AudioPreference = AudioPreference.Dub }, new EpisodeFile(), ReleaseAttribute.DubOnly).Should().BeFalse();
        }

        [Test]
        public void should_not_upgrade_when_release_has_no_english_audio()
        {
            DubUpgradeHelper.IsDubUpgrade(new Series { AudioPreference = AudioPreference.Dub }, File("jpn"), ReleaseAttribute.JapaneseAudio).Should().BeFalse();
        }

        [Test]
        public void should_not_upgrade_when_file_attributes_include_english_audio()
        {
            var file = File("jpn");
            file.ReleaseAttributes = ReleaseAttribute.DualAudio;

            DubUpgradeHelper.IsDubUpgrade(new Series { AudioPreference = AudioPreference.Dub }, file, ReleaseAttribute.DubOnly).Should().BeFalse();
        }
    }
}
