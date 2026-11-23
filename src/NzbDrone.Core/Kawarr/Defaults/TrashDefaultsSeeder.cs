using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using NLog;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Profiles;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.Kawarr.Defaults
{
    public interface ITrashDefaultsSeeder
    {
        void SeedIfEmpty();
        List<QualityProfile> CreateProfiles();
    }

    // Seeds the bundled TRaSH Guides anime snapshot (MIT, see Kawarr/Defaults/Trash/LICENSE and SOURCE.md)
    public class TrashDefaultsSeeder : ITrashDefaultsSeeder
    {
        private const string MergedProfileName = "Anime 1080p";
        private const string RemuxProfileName = "Anime Remux 1080p";
        private const int FirstGroupId = 1000;

        private static readonly Dictionary<string, Type> SpecificationTypes = new[]
        {
            typeof(ReleaseTitleSpecification),
            typeof(ReleaseGroupSpecification),
            typeof(SourceSpecification),
            typeof(ResolutionSpecification),
            typeof(LanguageSpecification),
            typeof(IndexerFlagSpecification),
            typeof(SizeSpecification),
            typeof(ReleaseTypeSpecification)
        }.ToDictionary(t => t.Name);

        // TRaSH names qualities the way Kawarr did before Kawarr relabelled the TV ones; the ids are unchanged
        private static readonly Dictionary<string, Quality> LegacyQualityNames = new(StringComparer.OrdinalIgnoreCase)
        {
            ["SDTV"] = Quality.SDTV,
            ["HDTV-720p"] = Quality.HDTV720p,
            ["HDTV-1080p"] = Quality.HDTV1080p,
            ["HDTV-2160p"] = Quality.HDTV2160p,
            ["Raw-HD"] = Quality.RAWHD
        };

        private readonly ICustomFormatService _formatService;
        private readonly Logger _logger;

        public TrashDefaultsSeeder(ICustomFormatService formatService, Logger logger)
        {
            _formatService = formatService;
            _logger = logger;
        }

        public void SeedIfEmpty()
        {
            if (_formatService.All().Any())
            {
                return;
            }

            _logger.Info("Setting up bundled anime custom formats");

            foreach (var json in ReadResources(".Trash.cf."))
            {
                var format = ToCustomFormat(json);

                if (format.Specifications.Count == 0)
                {
                    _logger.Warn("Skipping custom format {0}: none of its specifications are supported", format.Name);
                    continue;
                }

                _formatService.Insert(format);
            }
        }

        public List<QualityProfile> CreateProfiles()
        {
            var formats = _formatService.All();
            var remux = ReadResources(".anime-remux-1080p.json").Single();
            var scores = ReadScores(remux, ReadResources(".Trash.cf."));

            return new List<QualityProfile>
            {
                CreateMergedProfile(formats, scores),
                CreateRemuxProfile(remux, formats, scores)
            };
        }

        private QualityProfile CreateMergedProfile(List<CustomFormat> formats, Dictionary<string, int> scores)
        {
            var group = new[]
            {
                Quality.Bluray1080pRemux,
                Quality.Bluray1080p,
                Quality.WEBDL1080p,
                Quality.WEBRip1080p,
                Quality.HDTV1080p,
                Quality.Bluray720p,
                Quality.WEBDL720p,
                Quality.WEBRip720p,
                Quality.HDTV720p
            };

            var mergedItem = new QualityProfileQualityItem
            {
                Id = FirstGroupId,
                Name = "Anime",
                Allowed = true,
                Items = group.OrderBy(Weight).Select(q => ToItem(q, true)).ToList()
            };

            var items = Quality.All
                .Where(q => !group.Contains(q))
                .OrderBy(Weight)
                .Select(q => ToItem(q, false))
                .Append(mergedItem)
                .ToList();

            return NewProfile(MergedProfileName, true, items, mergedItem.Id, 0, 10000, 1, formats, scores);
        }

        private QualityProfile CreateRemuxProfile(JsonElement json, List<CustomFormat> formats, Dictionary<string, int> scores)
        {
            var nextGroupId = FirstGroupId;
            var items = new List<QualityProfileQualityItem>();
            var used = new HashSet<int>();

            // TRaSH lists the best quality first, Kawarr profiles list it last
            foreach (var element in json.GetProperty("items").EnumerateArray().Reverse())
            {
                var name = element.GetProperty("name").GetString();
                var allowed = element.GetProperty("allowed").GetBoolean();

                if (element.TryGetProperty("items", out var members))
                {
                    var qualities = members.EnumerateArray()
                        .Select(m => FindQuality(m.GetString()))
                        .Where(q => q != null && used.Add(q.Id))
                        .OrderBy(Weight)
                        .ToList();

                    if (qualities.Any())
                    {
                        items.Add(new QualityProfileQualityItem
                        {
                            Id = nextGroupId++,
                            Name = name,
                            Allowed = allowed,
                            Items = qualities.Select(q => ToItem(q, allowed)).ToList()
                        });
                    }
                }
                else
                {
                    var quality = FindQuality(name);

                    if (quality != null && used.Add(quality.Id))
                    {
                        items.Add(ToItem(quality, allowed));
                    }
                }
            }

            // Qualities TRaSH does not mention stay available in the list, disallowed
            var missing = Quality.All.Where(q => !used.Contains(q.Id)).OrderBy(Weight).Select(q => ToItem(q, false));
            items.InsertRange(0, missing);

            var cutoffName = json.GetProperty("cutoff").GetString();
            var cutoffQuality = FindQuality(cutoffName);
            var cutoff = items.FirstOrDefault(i => i.Name == cutoffName) ??
                         items.FirstOrDefault(i => i.Quality != null && i.Quality == cutoffQuality) ??
                         throw new InvalidOperationException($"TRaSH profile cutoff '{cutoffName}' matches no quality or group");

            return NewProfile(
                RemuxProfileName,
                json.GetProperty("upgradeAllowed").GetBoolean(),
                items,
                cutoff.Quality?.Id ?? cutoff.Id,
                json.GetProperty("minFormatScore").GetInt32(),
                json.GetProperty("cutoffFormatScore").GetInt32(),
                json.GetProperty("minUpgradeFormatScore").GetInt32(),
                formats,
                scores);
        }

        private static QualityProfile NewProfile(string name, bool upgradeAllowed, List<QualityProfileQualityItem> items, int cutoff, int minFormatScore, int cutoffFormatScore, int minUpgradeFormatScore, List<CustomFormat> formats, Dictionary<string, int> scores)
        {
            return new QualityProfile
            {
                Name = name,
                UpgradeAllowed = upgradeAllowed,
                Cutoff = cutoff,
                Items = items,
                MinFormatScore = minFormatScore,
                CutoffFormatScore = cutoffFormatScore,
                MinUpgradeFormatScore = minUpgradeFormatScore,
                FormatItems = formats.Select(f => new ProfileFormatItem
                {
                    Format = f,
                    Score = scores.GetValueOrDefault(f.Name)
                }).ToList()
            };
        }

        // Score of each bundled format in the TRaSH profile's score set, falling back to the default set
        private static Dictionary<string, int> ReadScores(JsonElement profile, List<JsonElement> formatJson)
        {
            var set = profile.TryGetProperty("trash_score_set", out var setElement) ? setElement.GetString() : null;
            var scores = new Dictionary<string, int>();

            foreach (var element in formatJson)
            {
                if (!element.TryGetProperty("trash_scores", out var trashScores))
                {
                    continue;
                }

                if ((set != null && trashScores.TryGetProperty(set, out var score)) || trashScores.TryGetProperty("default", out score))
                {
                    scores[element.GetProperty("name").GetString()] = score.GetInt32();
                }
            }

            return scores;
        }

        public CustomFormat ToCustomFormat(JsonElement json)
        {
            var format = new CustomFormat
            {
                Name = json.GetProperty("name").GetString(),
                IncludeCustomFormatWhenRenaming = json.GetProperty("includeCustomFormatWhenRenaming").GetBoolean(),
                Specifications = new List<ICustomFormatSpecification>()
            };

            foreach (var spec in json.GetProperty("specifications").EnumerateArray())
            {
                var implementation = spec.GetProperty("implementation").GetString();

                if (!SpecificationTypes.TryGetValue(implementation, out var type))
                {
                    _logger.Warn("Skipping unsupported specification {0} of custom format {1}", implementation, format.Name);
                    continue;
                }

                var instance = (CustomFormatSpecificationBase)Activator.CreateInstance(type);

                instance.Name = spec.GetProperty("name").GetString();
                instance.Negate = spec.GetProperty("negate").GetBoolean();
                instance.Required = spec.GetProperty("required").GetBoolean();

                foreach (var field in spec.GetProperty("fields").EnumerateObject())
                {
                    var property = type.GetProperty(field.Name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);

                    property?.SetValue(instance, field.Value.Deserialize(property.PropertyType));
                }

                format.Specifications.Add(instance);
            }

            return format;
        }

        private static Quality FindQuality(string name)
        {
            return LegacyQualityNames.GetValueOrDefault(name) ??
                   Quality.All.FirstOrDefault(q => string.Equals(q.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        private static int Weight(Quality quality)
        {
            return Quality.DefaultQualityDefinitions.First(d => d.Quality == quality).Weight;
        }

        private static QualityProfileQualityItem ToItem(Quality quality, bool allowed)
        {
            var definition = Quality.DefaultQualityDefinitions.First(d => d.Quality == quality);

            return new QualityProfileQualityItem
            {
                Quality = quality,
                Allowed = allowed,
                MinSize = definition.MinSize,
                MaxSize = definition.MaxSize,
                PreferredSize = definition.PreferredSize
            };
        }

        // Documents are disposed right away; the cloned root elements stay valid on their own
        private static List<JsonElement> ReadResources(string nameFragment)
        {
            var assembly = typeof(TrashDefaultsSeeder).Assembly;

            return assembly.GetManifestResourceNames()
                .Where(n => n.Contains(nameFragment, StringComparison.Ordinal) && n.EndsWith(".json", StringComparison.Ordinal))
                .OrderBy(n => n, StringComparer.Ordinal)
                .Select(n =>
                {
                    using var stream = assembly.GetManifestResourceStream(n);
                    using var document = JsonDocument.Parse(stream);

                    return document.RootElement.Clone();
                })
                .ToList();
        }
    }
}
