using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.ImportLists;
using NzbDrone.Core.ImportLists.ImportListItems;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.ImportListTests
{
    public class ImportListItemServiceFixture : CoreTest<ImportListItemService>
    {
        private void GivenExisting(List<ImportListItemInfo> existing)
        {
            Mocker.GetMock<IImportListItemRepository>()
                .Setup(v => v.GetAllForLists(It.IsAny<List<int>>()))
                .Returns(existing);
        }

        [Test]
        public void should_insert_new_update_existing_and_delete_missing_based_on_anidb_id()
        {
            var existing = Builder<ImportListItemInfo>.CreateListOfSize(2)
                .All()
                .With(s => s.AniDbId = 0)
                .With(s => s.MalId = 0)
                .With(s => s.AniListId = 0)
                .TheFirst(1)
                .With(s => s.AniDbId = 6)
                .TheNext(1)
                .With(s => s.AniDbId = 7)
                .Build().ToList();

            var newItem = Builder<ImportListItemInfo>.CreateNew()
                .With(s => s.AniDbId = 5)
                .With(s => s.MalId = 0)
                .With(s => s.AniListId = 0)
                .Build();

            var updatedItem = Builder<ImportListItemInfo>.CreateNew()
                .With(s => s.AniDbId = 6)
                .With(s => s.MalId = 0)
                .With(s => s.AniListId = 0)
                .Build();

            GivenExisting(existing);
            var newItems = new List<ImportListItemInfo> { newItem, updatedItem };

            var numDeleted = Subject.SyncSeriesForList(newItems, 1);

            numDeleted.Should().Be(1);

            Mocker.GetMock<IImportListItemRepository>()
                .Verify(v => v.InsertMany(It.Is<List<ImportListItemInfo>>(s => s.Count == 1 && s[0].AniDbId == newItem.AniDbId)), Times.Once());

            Mocker.GetMock<IImportListItemRepository>()
                .Verify(v => v.UpdateMany(It.Is<List<ImportListItemInfo>>(s => s.Count == 1 && s[0].AniDbId == updatedItem.AniDbId)), Times.Once());

            Mocker.GetMock<IImportListItemRepository>()
                .Verify(v => v.DeleteMany(It.Is<List<ImportListItemInfo>>(s => s.Count == 1 && s[0].AniDbId != newItem.AniDbId && s[0].AniDbId != updatedItem.AniDbId)), Times.Once());
        }

        [Test]
        public void should_insert_new_update_existing_and_delete_missing_based_on_mal_id()
        {
            var existing = Builder<ImportListItemInfo>.CreateListOfSize(2)
                .All()
                .With(s => s.AniDbId = 0)
                .With(s => s.MalId = 0)
                .With(s => s.AniListId = 0)
                .TheFirst(1)
                .With(s => s.MalId = 6)
                .TheNext(1)
                .With(s => s.MalId = 7)
                .Build().ToList();

            var newItem = Builder<ImportListItemInfo>.CreateNew()
                .With(s => s.AniDbId = 0)
                .With(s => s.MalId = 5)
                .With(s => s.AniListId = 0)
                .Build();

            var updatedItem = Builder<ImportListItemInfo>.CreateNew()
                .With(s => s.AniDbId = 0)
                .With(s => s.MalId = 6)
                .With(s => s.AniListId = 0)
                .Build();

            GivenExisting(existing);
            var newItems = new List<ImportListItemInfo> { newItem, updatedItem };

            var numDeleted = Subject.SyncSeriesForList(newItems, 1);

            numDeleted.Should().Be(1);

            Mocker.GetMock<IImportListItemRepository>()
                .Verify(v => v.InsertMany(It.Is<List<ImportListItemInfo>>(s => s.Count == 1 && s[0].MalId == newItem.MalId)), Times.Once());

            Mocker.GetMock<IImportListItemRepository>()
                .Verify(v => v.UpdateMany(It.Is<List<ImportListItemInfo>>(s => s.Count == 1 && s[0].MalId == updatedItem.MalId)), Times.Once());

            Mocker.GetMock<IImportListItemRepository>()
                .Verify(v => v.DeleteMany(It.Is<List<ImportListItemInfo>>(s => s.Count == 1 && s[0].MalId != newItem.MalId && s[0].MalId != updatedItem.MalId)), Times.Once());
        }

        [Test]
        public void should_insert_new_update_existing_and_delete_missing_based_on_anilist_id()
        {
            var existing = Builder<ImportListItemInfo>.CreateListOfSize(2)
                .All()
                .With(s => s.AniDbId = 0)
                .With(s => s.MalId = 0)
                .With(s => s.AniListId = 0)
                .TheFirst(1)
                .With(s => s.AniListId = 6)
                .TheNext(1)
                .With(s => s.AniListId = 7)
                .Build().ToList();

            var newItem = Builder<ImportListItemInfo>.CreateNew()
                .With(s => s.AniDbId = 0)
                .With(s => s.MalId = 0)
                .With(s => s.AniListId = 5)
                .Build();

            var updatedItem = Builder<ImportListItemInfo>.CreateNew()
                .With(s => s.AniDbId = 0)
                .With(s => s.MalId = 0)
                .With(s => s.AniListId = 6)
                .Build();

            GivenExisting(existing);
            var newItems = new List<ImportListItemInfo> { newItem, updatedItem };

            var numDeleted = Subject.SyncSeriesForList(newItems, 1);

            numDeleted.Should().Be(1);

            Mocker.GetMock<IImportListItemRepository>()
                .Verify(v => v.InsertMany(It.Is<List<ImportListItemInfo>>(s => s.Count == 1 && s[0].AniListId == newItem.AniListId)), Times.Once());

            Mocker.GetMock<IImportListItemRepository>()
                .Verify(v => v.UpdateMany(It.Is<List<ImportListItemInfo>>(s => s.Count == 1 && s[0].AniListId == updatedItem.AniListId)), Times.Once());

            Mocker.GetMock<IImportListItemRepository>()
                .Verify(v => v.DeleteMany(It.Is<List<ImportListItemInfo>>(s => s.Count == 1 && s[0].AniListId != newItem.AniListId && s[0].AniListId != updatedItem.AniListId)), Times.Once());
        }

        [Test]
        public void should_update_watch_state_of_existing_items()
        {
            var existing = new List<ImportListItemInfo>
            {
                new ImportListItemInfo { ImportListId = 1, AniDbId = 9541, WatchedEpisodes = 3, EntryStatus = ImportListEntryStatus.Active }
            };

            GivenExisting(existing);

            Subject.SyncSeriesForList(
                new List<ImportListItemInfo>
                {
                    new ImportListItemInfo { AniDbId = 9541, WatchedEpisodes = 12, EntryStatus = ImportListEntryStatus.Completed }
                },
                1);

            Mocker.GetMock<IImportListItemRepository>()
                .Verify(v => v.UpdateMany(It.Is<List<ImportListItemInfo>>(s => s.Count == 1 && s[0].WatchedEpisodes == 12 && s[0].EntryStatus == ImportListEntryStatus.Completed)), Times.Once());
        }
    }
}
