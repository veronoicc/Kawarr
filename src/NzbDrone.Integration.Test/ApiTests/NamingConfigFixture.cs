using FluentAssertions;
using NUnit.Framework;

namespace NzbDrone.Integration.Test.ApiTests
{
    [TestFixture]
    public class NamingConfigFixture : IntegrationTest
    {
        [Test]
        public void should_be_able_to_get()
        {
            NamingConfig.GetSingle().Should().NotBeNull();
        }

        [Test]
        public void should_be_able_to_get_by_id()
        {
            var config = NamingConfig.GetSingle();
            NamingConfig.Get(config.Id).Should().NotBeNull();
            NamingConfig.Get(config.Id).Id.Should().Be(config.Id);
        }

        [Test]
        public void should_be_able_to_update()
        {
            var config = NamingConfig.GetSingle();
            config.RenameEpisodes = false;
            config.AnimeEpisodeFormat = "{Series Title} - S{Output Season:00}E{Output Episode:00} - {Episode Title}";

            var result = NamingConfig.Put(config);
            result.RenameEpisodes.Should().BeFalse();
            result.AnimeEpisodeFormat.Should().Be(config.AnimeEpisodeFormat);
            result.StandardEpisodeFormat.Should().Be(config.AnimeEpisodeFormat);
        }

        [Test]
        public void should_get_bad_request_if_episode_format_is_empty()
        {
            var config = NamingConfig.GetSingle();
            config.RenameEpisodes = true;
            config.AnimeEpisodeFormat = "";

            var errors = NamingConfig.InvalidPut(config);
            errors.Should().NotBeNull();
        }

        [Test]
        public void should_get_bad_request_if_episode_format_doesnt_contain_episode_or_absolute()
        {
            var config = NamingConfig.GetSingle();
            config.RenameEpisodes = true;
            config.AnimeEpisodeFormat = "{Series Title} - {season} - {Episode Title}";

            var errors = NamingConfig.InvalidPut(config);
            errors.Should().NotBeNull();
        }

        [Test]
        public void should_get_bad_request_if_franchise_folder_format_does_not_contain_franchise_title()
        {
            var config = NamingConfig.GetSingle();
            config.RenameEpisodes = true;
            config.FranchiseFolderFormat = "{Entry Title}";

            var errors = NamingConfig.InvalidPut(config);
            errors.Should().NotBeNull();
        }

        [Test]
        public void should_get_bad_request_if_series_folder_format_does_not_contain_series_title()
        {
            var config = NamingConfig.GetSingle();
            config.RenameEpisodes = true;
            config.SeriesFolderFormat = "This and That";

            var errors = NamingConfig.InvalidPut(config);
            errors.Should().NotBeNull();
        }
    }
}
