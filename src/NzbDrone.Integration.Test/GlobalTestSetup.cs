using System.IO;
using System.Linq;
using NUnit.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Integration.Test
{
    [SetUpFixture]
    public class GlobalTestSetup
    {
        private ReferenceDataServer _referenceData;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            NzbDroneRunner.EnsureUiContent();

            // Every instance downloads titles, id mappings and community data on start; serve those locally instead of hitting AniDB and GitHub.
            _referenceData = new ReferenceDataServer(Path.Combine(TestContext.CurrentContext.TestDirectory, "Files", "ReferenceData"));
            _referenceData.Start();

            foreach (var (key, value) in _referenceData.EnvironmentVariables)
            {
                NzbDroneRunner.EnvironmentOverrides[key] = value;
            }
        }

        [OneTimeTearDown]
        public void OneTimeTearDown()
        {
            TestContext.Progress.WriteLine("Reference data server handled {0} requests:\n{1}", _referenceData.Requests.Count, string.Join("\n", _referenceData.Requests.GroupBy(r => r.Split('?')[0]).Select(g => $"{g.Count(),5} {g.Key}")));

            _referenceData.Dispose();
            NzbDroneRunner.EnvironmentOverrides.Clear();
        }
    }
}
