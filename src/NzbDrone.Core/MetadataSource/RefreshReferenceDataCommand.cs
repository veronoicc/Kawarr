using NzbDrone.Core.Messaging.Commands;

namespace NzbDrone.Core.MetadataSource
{
    public class RefreshReferenceDataCommand : Command
    {
        public override bool SendUpdatesToClient => false;
    }
}
