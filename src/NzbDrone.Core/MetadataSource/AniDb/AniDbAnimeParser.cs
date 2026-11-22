using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.MetadataSource.AniDb
{
    public static class AniDbAnimeParser
    {
        private static readonly XName XmlLang = XNamespace.Xml + "lang";
        private static readonly Regex DateRegex = new Regex(@"^\s*(?<y>\d{4})(?:-(?<m>\d{1,2}))?(?:-(?<d>\d{1,2}))?", RegexOptions.Compiled);

        public static AniDbAnime Parse(string xml)
        {
            XElement root;

            try
            {
                root = XDocument.Parse(xml).Root;
            }
            catch (System.Xml.XmlException ex)
            {
                throw new AniDbException("AniDB returned malformed XML", ex);
            }

            if (root == null || root.Name.LocalName != "anime")
            {
                throw new AniDbException($"Unexpected AniDB response: <{root?.Name.LocalName}>");
            }

            return new AniDbAnime
            {
                Id = ParseInt(root.Attribute("id")?.Value),
                Restricted = string.Equals(root.Attribute("restricted")?.Value, "true", StringComparison.OrdinalIgnoreCase),
                Type = root.Element("type")?.Value,
                EpisodeCount = ParseInt(root.Element("episodecount")?.Value),
                StartDate = ParseDate(root.Element("startdate")?.Value),
                EndDate = ParseDate(root.Element("enddate")?.Value),
                Titles = root.Element("titles")?.Elements("title").Select(ParseTitle).ToList() ?? new List<AnimeTitle>(),
                Relations = root.Element("relatedanime")?.Elements("anime").Select(e => new AniDbRelation
                {
                    AniDbId = ParseInt(e.Attribute("id")?.Value),
                    RawType = e.Attribute("type")?.Value,
                    Title = e.Value
                }).ToList() ?? new List<AniDbRelation>(),
                Creators = root.Element("creators")?.Elements("name").Select(e => new AniDbCreator
                {
                    Id = ParseInt(e.Attribute("id")?.Value),
                    Type = e.Attribute("type")?.Value,
                    Name = e.Value
                }).ToList() ?? new List<AniDbCreator>(),
                Description = root.Element("description")?.Value,
                Picture = root.Element("picture")?.Value,
                Resources = ParseResources(root.Element("resources")),
                Tags = root.Element("tags")?.Elements("tag").Select(e => new AniDbTag
                {
                    Id = ParseInt(e.Attribute("id")?.Value),
                    Name = e.Element("name")?.Value,
                    Weight = ParseInt(e.Attribute("weight")?.Value)
                }).ToList() ?? new List<AniDbTag>(),
                Rating = ParseDecimal(root.Element("ratings")?.Element("permanent")?.Value ?? root.Element("ratings")?.Element("temporary")?.Value),
                Episodes = root.Element("episodes")?.Elements("episode").Select(ParseEpisode).ToList() ?? new List<AniDbEpisode>()
            };
        }

        private static AnimeTitle ParseTitle(XElement e)
        {
            return new AnimeTitle
            {
                Title = e.Value,
                Language = e.Attribute(XmlLang)?.Value,
                Type = ParseTitleType(e.Attribute("type")?.Value)
            };
        }

        private static AnimeTitleType ParseTitleType(string type)
        {
            // the HTTP API says "synonym", the titles dump says "syn"
            return type?.ToLowerInvariant() switch
            {
                "main" => AnimeTitleType.Main,
                "official" => AnimeTitleType.Official,
                "syn" or "synonym" => AnimeTitleType.Synonym,
                "short" => AnimeTitleType.Short,
                "card" => AnimeTitleType.Card,
                "kana" => AnimeTitleType.Kana,
                _ => AnimeTitleType.Synonym
            };
        }

        private static Dictionary<int, List<string>> ParseResources(XElement resources)
        {
            var result = new Dictionary<int, List<string>>();

            if (resources == null)
            {
                return result;
            }

            foreach (var resource in resources.Elements("resource"))
            {
                var type = ParseInt(resource.Attribute("type")?.Value);
                var identifiers = resource.Descendants("identifier").Select(i => i.Value).ToList();

                if (!result.TryGetValue(type, out var list))
                {
                    result[type] = list = new List<string>();
                }

                list.AddRange(identifiers);
            }

            return result;
        }

        private static AniDbEpisode ParseEpisode(XElement e)
        {
            var epno = e.Element("epno");

            return new AniDbEpisode
            {
                Id = ParseInt(e.Attribute("id")?.Value),
                Type = ParseInt(epno?.Attribute("type")?.Value),
                EpNo = epno?.Value,
                Length = ParseInt(e.Element("length")?.Value),
                AirDate = ParseDate(e.Element("airdate")?.Value),
                Titles = e.Elements("title")
                          .Where(t => t.Attribute(XmlLang) != null)
                          .GroupBy(t => t.Attribute(XmlLang).Value)
                          .ToDictionary(g => g.Key, g => g.First().Value),
                Summary = e.Element("summary")?.Value,
                Rating = ParseDecimal(e.Element("rating")?.Value)
            };
        }

        private static int ParseInt(string value)
        {
            return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) ? result : 0;
        }

        private static decimal? ParseDecimal(string value)
        {
            return decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var result) ? result : null;
        }

        // AniDB dates may be YYYY, YYYY-MM or YYYY-MM-DD, with 00 for unknown parts: normalise to the first day.
        private static DateTime? ParseDate(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            var match = DateRegex.Match(value);

            if (!match.Success)
            {
                return null;
            }

            var year = int.Parse(match.Groups["y"].Value, CultureInfo.InvariantCulture);
            var month = match.Groups["m"].Success ? int.Parse(match.Groups["m"].Value, CultureInfo.InvariantCulture) : 1;
            var day = match.Groups["d"].Success ? int.Parse(match.Groups["d"].Value, CultureInfo.InvariantCulture) : 1;

            if (year < 1)
            {
                return null;
            }

            if (month < 1 || month > 12)
            {
                month = 1;
                day = 1;
            }

            if (day < 1 || day > DateTime.DaysInMonth(year, month))
            {
                day = 1;
            }

            return new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Utc);
        }
    }
}
