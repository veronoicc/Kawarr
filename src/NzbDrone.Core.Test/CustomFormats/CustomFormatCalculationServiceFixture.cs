using System.Collections.Generic;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.CustomFormats
{
    [TestFixture]
    public class CustomFormatCalculationServiceFixture : CoreTest<CustomFormatCalculationService>
    {
        private CustomFormat _dualAudio;
        private CustomFormat _uncensored;
        private Series _series;

        [SetUp]
        public void Setup()
        {
            _dualAudio = new CustomFormat("Dual", new ReleaseAttributeSpecification { Name = "Dual", Value = (int)ReleaseAttribute.DualAudio }) { Id = 1 };
            _uncensored = new CustomFormat("Uncensored", new ReleaseAttributeSpecification { Name = "Unc", Value = (int)ReleaseAttribute.Uncensored }) { Id = 2 };
            _series = new Series { Title = "Title" };

            Mocker.GetMock<ICustomFormatService>()
                  .Setup(s => s.All())
                  .Returns(new List<CustomFormat> { _dualAudio, _uncensored });
        }

        [Test]
        public void should_set_attributes_for_release_input()
        {
            var info = Parser.Parser.ParseTitle("[Group] Title - 01 [BD 1080p HEVC 10bit FLAC Dual-Audio]");
            var remote = new RemoteEpisode { ParsedEpisodeInfo = info, Series = _series, Languages = new List<Language>() };

            var formats = Subject.ParseCustomFormat(remote, 1000);

            formats.Should().Equal(_dualAudio);
        }

        [Test]
        public void should_set_attributes_for_episode_file_from_name_and_stored_flags()
        {
            var file = new EpisodeFile
            {
                SceneName = "[Group] Title - 01 [Dual-Audio]",
                RelativePath = "Season 01/Title - 01.mkv",
                ReleaseAttributes = ReleaseAttribute.Uncensored,
                Languages = new List<Language>()
            };

            Subject.ParseCustomFormat(file, _series).Should().BeEquivalentTo(new[] { _dualAudio, _uncensored });
        }

        [Test]
        public void should_match_stored_attributes_when_the_file_name_has_none()
        {
            var file = new EpisodeFile
            {
                RelativePath = "Season 01/Title - 01.mkv",
                ReleaseAttributes = ReleaseAttribute.DualAudio,
                Languages = new List<Language>()
            };

            Subject.ParseCustomFormat(file, _series).Should().Equal(_dualAudio);
        }
    }
}
