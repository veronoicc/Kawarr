using System.Linq;

namespace NzbDrone.Core.Tv
{
    public static class AniDbEpisodeNumbering
    {
        public const int RegularSeason = 1;
        public const int OtherSeason = 0;

        public const int Special = 0;
        public const int Credit = 100;
        public const int Trailer = 200;
        public const int Parody = 300;
        public const int Other = 400;

        // ponytail: AniDB addressing allows 100 episodes per type; P101 and O1 both map to (0, 401).
        // Identity is AniDbEpisodeId; widen the offsets only if Anime-Lists compatibility is dropped.

        // AniDB epno + epno@type (1 regular, 2 S, 3 C, 4 T, 5 P, 6 O) -> (season, episode) in AniDB addressing
        public static (int Season, int Episode) FromEpNo(string epno, int type)
        {
            var number = int.Parse(new string(epno.Where(char.IsDigit).ToArray()));

            return type switch
            {
                (int)AniDbEpisodeType.Regular => (RegularSeason, number),
                (int)AniDbEpisodeType.Special => (OtherSeason, Special + number),
                (int)AniDbEpisodeType.Credit => (OtherSeason, Credit + number),
                (int)AniDbEpisodeType.Trailer => (OtherSeason, Trailer + number),
                (int)AniDbEpisodeType.Parody => (OtherSeason, Parody + number),
                _ => (OtherSeason, Other + number)
            };
        }

        public static string ToEpNo(int season, int episode)
        {
            if (season == RegularSeason)
            {
                return episode.ToString();
            }

            return (episode / 100) switch
            {
                0 => $"S{episode}",
                1 => $"C{episode - Credit}",
                2 => $"T{episode - Trailer}",
                3 => $"P{episode - Parody}",
                _ => $"O{episode - Other}"
            };
        }
    }
}
