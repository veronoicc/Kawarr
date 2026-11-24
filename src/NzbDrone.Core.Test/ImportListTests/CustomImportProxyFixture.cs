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

        [TestCase("[9541, 10944]", new[] { 9541, 10944 })]
        [TestCase("9541\n10944\n", new[] { 9541, 10944 })]
        [TestCase("# my list\n9541\n\n  10944  \r\n# done", new[] { 9541, 10944 })]
        [TestCase("9541\nnot-an-id\n-3\n10944", new[] { 9541, 10944 })]
        [TestCase("", new int[0])]
        public void should_parse_anidb_ids_and_skip_malformed_lines(string content, int[] expected)
        {
            CustomImportProxy.ParseAniDbIds(content, Logger).Should().Equal(expected);
        }
    }
}
