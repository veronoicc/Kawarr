using Moq;
using NUnit.Framework;
using NzbDrone.Core.Lifecycle;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MetadataSource
{
    [TestFixture]
    public class ReferenceDataServiceFixture : CoreTest<ReferenceDataService>
    {
        [Test]
        public void should_update_titles_and_mappings_on_command()
        {
            Subject.Execute(new RefreshReferenceDataCommand());

            Mocker.GetMock<IAniDbTitlesService>().Verify(s => s.UpdateIfStale(), Times.Once());
            Mocker.GetMock<IAnimeMappingService>().Verify(s => s.UpdateIfStale(), Times.Once());
        }

        [Test]
        public void should_queue_refresh_on_startup_when_titles_table_empty()
        {
            Mocker.GetMock<IAniDbTitlesRepository>().Setup(r => r.HasItems()).Returns(false);
            Mocker.GetMock<IAnimeIdMappingRepository>().Setup(r => r.HasItems()).Returns(true);

            Subject.Handle(new ApplicationStartedEvent());

            Mocker.GetMock<IManageCommandQueue>().Verify(q => q.Push(It.IsAny<RefreshReferenceDataCommand>(), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), Times.Once());
        }

        [Test]
        public void should_queue_refresh_on_startup_when_mappings_table_empty()
        {
            Mocker.GetMock<IAniDbTitlesRepository>().Setup(r => r.HasItems()).Returns(true);
            Mocker.GetMock<IAnimeIdMappingRepository>().Setup(r => r.HasItems()).Returns(false);

            Subject.Handle(new ApplicationStartedEvent());

            Mocker.GetMock<IManageCommandQueue>().Verify(q => q.Push(It.IsAny<RefreshReferenceDataCommand>(), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), Times.Once());
        }

        [Test]
        public void should_not_queue_refresh_on_startup_when_tables_filled()
        {
            Mocker.GetMock<IAniDbTitlesRepository>().Setup(r => r.HasItems()).Returns(true);
            Mocker.GetMock<IAnimeIdMappingRepository>().Setup(r => r.HasItems()).Returns(true);

            Subject.Handle(new ApplicationStartedEvent());

            Mocker.GetMock<IManageCommandQueue>().Verify(q => q.Push(It.IsAny<RefreshReferenceDataCommand>(), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), Times.Never());
        }
    }
}
