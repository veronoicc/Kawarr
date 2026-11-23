using FluentAssertions;
using NLog;
using NUnit.Framework;
using NzbDrone.Common.Instrumentation;
using NzbDrone.Core.ImportLists.Custom;

namespace NzbDrone.Core.Test.ImportListTests
{
    [TestFixture]
    public class CustomImportProxyFixture
    {
        private static readonly Logger Logger = NzbDroneLogger.GetLogger(typeof(CustomImportProxyFixture));

        [TestCase("[7525, 9134]", new[] { 7525, 9134 })]
        [TestCase("7525\n9134\n", new[] { 7525, 9134 })]
        [TestCase("# my list\n7525\n\n  9134  \r\n# done", new[] { 7525, 9134 })]
        [TestCase("7525\nnot-an-id\n-3\n9134", new[] { 7525, 9134 })]
        [TestCase("", new int[0])]
        public void should_parse_anidb_ids_and_skip_malformed_lines(string content, int[] expected)
        {
            CustomImportProxy.ParseAniDbIds(content, Logger).Should().Equal(expected);
        }
    }
}
