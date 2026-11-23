using System.Linq;
using FluentValidation.Validators;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Validation.Paths
{
    public class SeriesPathValidator : PropertyValidator
    {
        private readonly ISeriesService _seriesService;

        public SeriesPathValidator(ISeriesService seriesService)
        {
            _seriesService = seriesService;
        }

        protected override string GetDefaultMessageTemplate() => "Path '{path}' is already configured for another series";

        protected override bool IsValid(PropertyValidatorContext context)
        {
            if (context.PropertyValue == null)
            {
                return true;
            }

            var path = context.PropertyValue.ToString();

            context.MessageFormatter.AppendArgument("path", path);

            var instance = context.ParentContext.InstanceToValidate;
            var instanceId = (int)instance.GetType().GetProperty("Id").GetValue(instance);

            // Skip the path for this series and any invalid paths
            var sharing = _seriesService.GetAllSeriesPaths()
                                        .Where(s => s.Key != instanceId &&
                                                    s.Value.IsPathValid(PathValidationType.CurrentOs) &&
                                                    s.Value.PathEquals(path))
                                        .Select(s => s.Key)
                                        .ToList();

            if (sharing.Empty())
            {
                return true;
            }

            // Only series (resources) may share a folder, and only with entries of their franchise. Anything else
            // (recycle bin, root folders, ...) is rejected.
            var franchiseProperty = instance.GetType().GetProperty("FranchiseId");

            if (franchiseProperty == null)
            {
                return false;
            }

            int franchiseId;

            if (instanceId > 0)
            {
                // The stored franchise, never the one a client sent
                franchiseId = _seriesService.GetSeries(instanceId).FranchiseId;

                if (franchiseId == 0)
                {
                    return false;
                }
            }
            else
            {
                franchiseId = franchiseProperty.GetValue(instance) as int? ?? 0;

                // New series: the franchise is resolved after this check, AddSeriesValidator repeats it with the franchise set.
                if (franchiseId == 0)
                {
                    return true;
                }
            }

            return _seriesService.GetSeries(sharing).All(s => s.FranchiseId == franchiseId);
        }
    }
}
