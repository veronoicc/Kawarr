using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Extras.Others;

namespace NzbDrone.Core.Test.Extras.Others
{
    [TestFixture]
    public class BdExtrasClassifierFixture
    {
        [TestCase("[Group] Title - NCOP1 [BD 1080p].mkv", BdExtraKind.Extras)]
        [TestCase("Title - NCED2.mkv", BdExtraKind.Extras)]
        [TestCase("Title - creditless OP.mkv", BdExtraKind.Extras)]
        [TestCase("Title_Menu_01.mkv", BdExtraKind.Extras)]
        [TestCase("Title - CM01.mkv", BdExtraKind.Extras)]
        [TestCase("Title - Yokoku 03.mkv", BdExtraKind.Extras)]
        [TestCase("Title - Bonus.mkv", BdExtraKind.Extras)]
        [TestCase("Title - PV02.mkv", BdExtraKind.Trailers)]
        [TestCase("Title - Trailer.mkv", BdExtraKind.Trailers)]
        [TestCase("Title - teaser 2.mkv", BdExtraKind.Trailers)]
        [TestCase("Title - 03.mkv", BdExtraKind.None)]
        [TestCase("[Group] Title - 01 [BD 1080p].mkv", BdExtraKind.None)]
        [TestCase("Title - S1 [BD 1080p].mkv", BdExtraKind.None)]
        [TestCase("Title - Previously 01.mkv", BdExtraKind.None)]
        public void should_classify(string path, BdExtraKind expected)
        {
            BdExtrasClassifier.Classify(path).Should().Be(expected);
        }
    }
}
