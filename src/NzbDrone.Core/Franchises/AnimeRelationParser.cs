using System;
using System.Collections.Generic;
using System.Linq;
using NzbDrone.Core.MetadataSource.AniDb;

namespace NzbDrone.Core.Franchises
{
    public static class AnimeRelationParser
    {
        // "Side Story" -> SideStory, "Same Setting" -> SameSetting; anything unrecognised stays Unknown with RawType kept.
        public static AnimeRelationType Parse(string rawType)
        {
            var normalized = (rawType ?? string.Empty).Replace(" ", string.Empty);

            return Enum.TryParse<AnimeRelationType>(normalized, true, out var type) && type != AnimeRelationType.Unknown && Enum.IsDefined(type)
                ? type
                : AnimeRelationType.Unknown;
        }

        public static List<AnimeRelation> FromAnime(AniDbAnime anime)
        {
            return anime.Relations
                        .GroupBy(r => r.AniDbId)
                        .Select(g => g.First())
                        .Select(r => new AnimeRelation
                        {
                            AniDbId = anime.Id,
                            RelatedAniDbId = r.AniDbId,
                            RelationType = Parse(r.RawType),
                            RawType = r.RawType
                        })
                        .ToList();
        }
    }
}
