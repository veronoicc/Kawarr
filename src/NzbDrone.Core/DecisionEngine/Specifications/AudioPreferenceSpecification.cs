using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.DecisionEngine.Specifications
{
    public class AudioPreferenceSpecification : IDownloadDecisionEngineSpecification
    {
        public const ReleaseAttribute EnglishAudioAttributes = ReleaseAttribute.EnglishAudio | ReleaseAttribute.DualAudio | ReleaseAttribute.MultiAudio | ReleaseAttribute.DubOnly;

        public SpecificationPriority Priority => SpecificationPriority.Default;
        public RejectionType Type => RejectionType.Permanent;

        public DownloadSpecDecision IsSatisfiedBy(RemoteEpisode subject, ReleaseDecisionInformation information)
        {
            var attributes = subject.ParsedEpisodeInfo?.Attributes ?? ReleaseAttribute.None;
            var preference = subject.Series.AudioPreference;

            var accepted = preference switch
            {
                AudioPreference.Original => !attributes.HasFlag(ReleaseAttribute.DubOnly),
                AudioPreference.Dub => (attributes & EnglishAudioAttributes) != 0,
                AudioPreference.DualAudio => (attributes & (ReleaseAttribute.DualAudio | ReleaseAttribute.MultiAudio)) != 0,
                _ => true
            };

            return accepted
                ? DownloadSpecDecision.Accept()
                : DownloadSpecDecision.Reject(DownloadRejectionReason.AudioPreference, "Release audio does not match the {0} audio preference", preference);
        }
    }
}
