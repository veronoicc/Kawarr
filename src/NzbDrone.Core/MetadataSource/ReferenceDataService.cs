using NzbDrone.Core.Lifecycle;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.MetadataSource.Mappings;

namespace NzbDrone.Core.MetadataSource
{
    public class ReferenceDataService : IExecute<RefreshReferenceDataCommand>, IHandle<ApplicationStartedEvent>
    {
        private readonly IAniDbTitlesService _titlesService;
        private readonly IAnimeMappingService _mappingService;
        private readonly IAniDbTitlesRepository _titlesRepository;
        private readonly IAnimeIdMappingRepository _mappingRepository;
        private readonly IManageCommandQueue _commandQueueManager;

        public ReferenceDataService(IAniDbTitlesService titlesService,
                                    IAnimeMappingService mappingService,
                                    IAniDbTitlesRepository titlesRepository,
                                    IAnimeIdMappingRepository mappingRepository,
                                    IManageCommandQueue commandQueueManager)
        {
            _titlesService = titlesService;
            _mappingService = mappingService;
            _titlesRepository = titlesRepository;
            _mappingRepository = mappingRepository;
            _commandQueueManager = commandQueueManager;
        }

        public void Execute(RefreshReferenceDataCommand message)
        {
            _titlesService.UpdateIfStale();
            _mappingService.UpdateIfStale();
        }

        public void Handle(ApplicationStartedEvent message)
        {
            if (!_titlesRepository.HasItems() || !_mappingRepository.HasItems())
            {
                _commandQueueManager.Push(new RefreshReferenceDataCommand());
            }
        }
    }
}
