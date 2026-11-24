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
        [TestCase("Title_Menu.mkv", BdExtraKind.Extras)]
        [TestCase("Title - CM01.mkv", BdExtraKind.Extras)]
        [TestCase("Title - Yokoku.mkv", BdExtraKind.Extras)]
        [TestCase("Title - Bonus.mkv", BdExtraKind.Extras)]
        [TestCase("Title - PV02.mkv", BdExtraKind.Trailers)]
        [TestCase("Title - Trailer.mkv", BdExtraKind.Trailers)]
        [TestCase("Title - teaser 2.mkv", BdExtraKind.Trailers)]
        [TestCase("Title_Menu_01.mkv", BdExtraKind.Extras)]
        [TestCase("Title - Yokoku 03.mkv", BdExtraKind.Extras)]
        [TestCase("[Group] Title - NCOP 01 [BD 1080p].mkv", BdExtraKind.Extras)]
        [TestCase("[Group] Title - NCED 02 [BD 1080p].mkv", BdExtraKind.Extras)]
        [TestCase("Title - PV 02.mkv", BdExtraKind.Trailers)]
        [TestCase("[Group] Title S2 - NCOP1 [BD 1080p].mkv", BdExtraKind.Extras)]
        [TestCase("[Group] Title S2 - NCOP 01 [BD 1080p].mkv", BdExtraKind.Extras)]
        [TestCase("[Group] Title - S02 - NCOP 01 [BD 1080p].mkv", BdExtraKind.Extras)]
        [TestCase("[Group] Title Season 2 - NCED 02 [BD 1080p].mkv", BdExtraKind.Extras)]
        [TestCase("[Group] 86 - NCOP 01 [BD 1080p].mkv", BdExtraKind.Extras)]
        [TestCase("[Group] Title - Creditless OP 01 [BD 1080p].mkv", BdExtraKind.Extras)]
        [TestCase("[Group] Title - NCOP 01v2 [BD 1080p].mkv", BdExtraKind.Extras)]
        [TestCase("Title - 05 - Menu 2.mkv", BdExtraKind.None)]
        [TestCase("[Group] Title - 05 - Bonus 2 Electric Boogaloo [BD 1080p].mkv", BdExtraKind.None)]
        [TestCase("Attack on Titan - S01E05 - Menu 2 [Bluray-1080p][Group].mkv", BdExtraKind.None)]
        [TestCase("Title - S01E12 - The Trailer 3 Incident [WEBDL-1080p].mkv", BdExtraKind.None)]
        [TestCase("Title - 07 - Preview 1 of 2.mkv", BdExtraKind.None)]
        [TestCase("Title - 05 - Commercial 1.mkv", BdExtraKind.None)]
        [TestCase("[Group] Title - 05 [1080p] [PV1].mkv", BdExtraKind.None)]
        [TestCase("[Menu 2] Title - 05 [1080p].mkv", BdExtraKind.None)]
        [TestCase("Title - Previously 01.mkv", BdExtraKind.None)]
        [TestCase("[Group] Title - 05 - The Bonus Round.mkv", BdExtraKind.None)]
        [TestCase("[Menu] Title - 05 [1080p].mkv", BdExtraKind.None)]
        [TestCase("Attack on Titan - S01E05 - Today's Menu [Bluray-1080p][Group].mkv", BdExtraKind.None)]
        [TestCase("Title - 05 - Preview of the Finale.mkv", BdExtraKind.None)]
        [TestCase("[Group] Title - 01 [BD 1080p].mkv", BdExtraKind.None)]
        [TestCase("Title - S1 [BD 1080p].mkv", BdExtraKind.None)]
        public void should_classify(string path, BdExtraKind expected)
        {
            BdExtrasClassifier.Classify(path).Should().Be(expected);
        }
    }
}
