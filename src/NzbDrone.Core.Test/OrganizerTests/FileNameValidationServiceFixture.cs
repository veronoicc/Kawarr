using System.Collections.Generic;
using FluentAssertions;
using FluentValidation;
using NUnit.Framework;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.OrganizerTests
{
    [TestFixture]
    public class FileNameValidationServiceFixture : CoreTest<FileNameValidationService>
    {
        [Test]
        public void should_accept_absolute_only_anime_sample()
        {
            var sample = new SampleResult
            {
                FileName = "The Series Title's! - 001 - City Sushi",
                Episodes = new List<Episode>
                {
                    new Episode { SeasonNumber = 1, EpisodeNumber = 1, AbsoluteEpisodeNumber = 1 }
                }
            };

            Subject.ValidateAnimeFilename(sample).Should().BeNull();
        }

        [Test]
        public void should_accept_absolute_only_anime_format()
        {
            var validator = new InlineValidator<NamingConfig>();
            validator.RuleFor(c => c.AnimeEpisodeFormat).ValidAnimeEpisodeFormat();

            var config = new NamingConfig { AnimeEpisodeFormat = "{Series Title} - {absolute:000} - {Episode Title}" };

            validator.Validate(config).IsValid.Should().BeTrue();
        }
    }
}
