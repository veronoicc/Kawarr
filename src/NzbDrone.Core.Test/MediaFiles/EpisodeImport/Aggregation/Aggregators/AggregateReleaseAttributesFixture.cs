using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MediaFiles.EpisodeImport.Aggregation.Aggregators;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MediaFiles.EpisodeImport.Aggregation.Aggregators
{
    [TestFixture]
    public class AggregateReleaseAttributesFixture : CoreTest<AggregateReleaseAttributes>
    {
        [Test]
        public void should_combine_attributes_of_file_download_and_folder()
        {
            var localEpisode = new LocalEpisode
            {
                FileEpisodeInfo = Parser.Parser.ParseTitle("[Group] Series Title - 01 [1080p Dual-Audio]"),
                FolderEpisodeInfo = Parser.Parser.ParseTitle("[Group] Series Title [Batch] [10bit]")
            };

            Subject.Aggregate(localEpisode, null);

            localEpisode.ReleaseAttributes.Should().HaveFlag(ReleaseAttribute.DualAudio | ReleaseAttribute.Batch | ReleaseAttribute.TenBit);
        }

        [Test]
        public void should_have_no_attributes_without_parsed_info()
        {
            var localEpisode = new LocalEpisode();

            Subject.Aggregate(localEpisode, null);

            localEpisode.ReleaseAttributes.Should().Be(ReleaseAttribute.None);
        }
    }
}
