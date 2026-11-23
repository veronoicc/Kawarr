using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MetadataSource.AniDb
{
    [TestFixture]
    public class AniDbTitlesServiceFixture : CoreTest<AniDbTitlesService>
    {
        private const string Dump = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<animetitles>
  <anime aid=""7525"">
    <title xml:lang=""x-jat"" type=""main"">Ore no Imouto ga Konna ni Kawaii Wake ga Nai</title>
    <title xml:lang=""en"" type=""official"">Oreimo</title>
    <title xml:lang=""ja"" type=""short"">俺妹</title>
    <title xml:lang=""en"" type=""syn"">My Little Sister Can't Be This Cute</title>
  </anime>
  <anime aid=""86"">
    <title xml:lang=""x-jat"" type=""main"">86</title>
  </anime>
</animetitles>";

        private List<AniDbTitle> _replaced;

        [SetUp]
        public void Setup()
        {
            _replaced = null;

            Mocker.GetMock<IAniDbTitlesRepository>()
                  .Setup(r => r.ReplaceAll(It.IsAny<IList<AniDbTitle>>()))
                  .Callback<IList<AniDbTitle>>(t => _replaced = t.ToList());

            Mocker.GetMock<IAniDbTitlesRepository>()
                  .Setup(r => r.HasItems())
                  .Returns(true);
        }

        private static byte[] Gzip(string text)
        {
            using var output = new MemoryStream();

            using (var gzip = new GZipStream(output, CompressionLevel.Optimal, true))
            {
                var bytes = Encoding.UTF8.GetBytes(text);
                gzip.Write(bytes, 0, bytes.Length);
            }

            return output.ToArray();
        }

        private void GivenResponse(string urlPart, byte[] body, HttpStatusCode status = HttpStatusCode.OK)
        {
            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Execute(It.Is<HttpRequest>(r => r.Url.FullUri.Contains(urlPart))))
                  .Returns<HttpRequest>(r => new HttpResponse(r, new HttpHeader(), body, status));
        }

        [Test]
        public void should_parse_dump_into_typed_titles_with_clean_title()
        {
            var titles = AniDbTitlesService.ParseDump(new MemoryStream(Encoding.UTF8.GetBytes(Dump)));

            titles.Should().HaveCount(5);
            titles.Should().Contain(t => t.AniDbId == 7525 && t.Language == "x-jat" && t.Type == "main" && t.CleanTitle == "orenoimoutogakonnanikawaiiwakeganai");
            titles.Should().Contain(t => t.AniDbId == 86 && t.CleanTitle == "86");
        }

        [Test]
        public void should_download_and_replace_rows_when_stale()
        {
            GivenResponse("anime-titles.xml.gz", Gzip(Dump));

            Subject.UpdateIfStale();

            _replaced.Should().HaveCount(5);
            Mocker.GetMock<IConfigService>().VerifySet(c => c.AniDbTitlesLastDownload = It.IsAny<DateTime>(), Times.Once());
        }

        [Test]
        public void should_not_download_twice_within_24h()
        {
            Mocker.GetMock<IConfigService>().SetupGet(c => c.AniDbTitlesLastDownload).Returns(DateTime.UtcNow.AddHours(-2));

            Subject.UpdateIfStale();

            Mocker.GetMock<IHttpClient>().Verify(c => c.Execute(It.IsAny<HttpRequest>()), Times.Never());
            Mocker.GetMock<IAniDbTitlesRepository>().Verify(r => r.ReplaceAll(It.IsAny<IList<AniDbTitle>>()), Times.Never());
        }

        [Test]
        public void should_download_once_when_two_updates_run_concurrently()
        {
            var lastDownload = DateTime.MinValue;
            Mocker.GetMock<IConfigService>().SetupGet(c => c.AniDbTitlesLastDownload).Returns(() => lastDownload);
            Mocker.GetMock<IConfigService>().SetupSet(c => c.AniDbTitlesLastDownload = It.IsAny<DateTime>()).Callback<DateTime>(v => lastDownload = v);

            var requests = 0;

            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Execute(It.Is<HttpRequest>(r => r.Url.FullUri.Contains("anime-titles.xml.gz"))))
                  .Returns<HttpRequest>(r =>
                  {
                      System.Threading.Interlocked.Increment(ref requests);
                      System.Threading.Thread.Sleep(300);

                      return new HttpResponse(r, new HttpHeader(), Gzip(Dump), HttpStatusCode.OK);
                  });

            var subject = Subject;
            var first = System.Threading.Tasks.Task.Run(() => subject.UpdateIfStale());
            var second = System.Threading.Tasks.Task.Run(() => subject.UpdateIfStale());
            System.Threading.Tasks.Task.WaitAll(first, second);

            requests.Should().Be(1);
        }

        [Test]
        public void should_download_when_recent_but_table_empty()
        {
            Mocker.GetMock<IConfigService>().SetupGet(c => c.AniDbTitlesLastDownload).Returns(DateTime.UtcNow.AddHours(-2));
            Mocker.GetMock<IAniDbTitlesRepository>().Setup(r => r.HasItems()).Returns(false);
            GivenResponse("anime-titles.xml.gz", Gzip(Dump));

            Subject.UpdateIfStale();

            _replaced.Should().NotBeNull();
        }

        [Test]
        public void should_keep_existing_rows_when_download_and_fallback_fail()
        {
            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Execute(It.IsAny<HttpRequest>()))
                  .Throws(new HttpException(new HttpRequest("https://anidb.net"), new HttpResponse(new HttpRequest("https://anidb.net"), new HttpHeader(), string.Empty, HttpStatusCode.Forbidden)));

            Subject.UpdateIfStale();

            _replaced.Should().BeNull();
            Subject.LastUpdateError.Should().NotBeNullOrEmpty();
            Mocker.GetMock<IConfigService>().VerifySet(c => c.AniDbTitlesLastDownload = It.IsAny<DateTime>(), Times.Never());
            ExceptionVerification.ExpectedWarns(2);
        }

        [Test]
        public void should_keep_existing_rows_when_dump_is_malformed()
        {
            GivenResponse("anime-titles.xml.gz", Gzip("<html>challenge</html>"));
            GivenResponse("anime-offline-database", Encoding.UTF8.GetBytes("not json"));

            Subject.UpdateIfStale();

            _replaced.Should().BeNull();
            Subject.LastUpdateError.Should().NotBeNullOrEmpty();
            ExceptionVerification.ExpectedWarns(2);
        }

        [Test]
        public void should_fall_back_to_offline_database_when_anidb_blocks()
        {
            var json = @"{ ""data"": [
              { ""sources"": [ ""https://anidb.net/anime/7525"", ""https://myanimelist.net/anime/8769"" ], ""title"": ""Ore no Imouto ga Konna ni Kawaii Wake ga Nai"", ""synonyms"": [ ""Oreimo"", ""My Little Sister Can't Be This Cute"" ] },
              { ""sources"": [ ""https://myanimelist.net/anime/1"" ], ""title"": ""No AniDB source"", ""synonyms"": [] }
            ] }";

            GivenResponse("anime-titles.xml.gz", Encoding.UTF8.GetBytes("<html>Just a moment...</html>"), HttpStatusCode.OK);
            GivenResponse("anime-offline-database", Encoding.UTF8.GetBytes(json));

            Subject.UpdateIfStale();

            _replaced.Should().HaveCount(3);
            _replaced.Should().OnlyContain(t => t.AniDbId == 7525);
            _replaced.Should().Contain(t => t.Type == "main" && t.Language == "x-jat" && t.Title == "Ore no Imouto ga Konna ni Kawaii Wake ga Nai");
            _replaced.Count(t => t.Type == "syn").Should().Be(2);
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_rank_exact_then_prefix_then_contains()
        {
            Mocker.GetMock<IAniDbTitlesRepository>()
                  .Setup(r => r.FindByCleanTitleContaining("naruto", It.IsAny<int>()))
                  .Returns(new List<AniDbTitle>
                  {
                      new AniDbTitle { AniDbId = 2, Title = "Boruto Naruto Next", CleanTitle = "borutonarutonext", Type = "official", Language = "en" },
                      new AniDbTitle { AniDbId = 1, Title = "Naruto Shippuuden", CleanTitle = "narutoshippuuden", Type = "main", Language = "x-jat" },
                      new AniDbTitle { AniDbId = 3, Title = "Naruto", CleanTitle = "naruto", Type = "main", Language = "x-jat" },
                      new AniDbTitle { AniDbId = 3, Title = "Naruto Old Name", CleanTitle = "narutooldname", Type = "syn", Language = "en" }
                  });

            var result = Subject.Search("Naruto", 10);

            result.Select(t => t.AniDbId).Should().Equal(3, 1, 2);
            result.Select(t => t.Title).First().Should().Be("Naruto");
        }

        [Test]
        public void should_limit_search_results()
        {
            Mocker.GetMock<IAniDbTitlesRepository>()
                  .Setup(r => r.FindByCleanTitleContaining("a", It.IsAny<int>()))
                  .Returns(Enumerable.Range(1, 20).Select(i => new AniDbTitle { AniDbId = i, Title = "A" + i, CleanTitle = "a" + i, Type = "main", Language = "x-jat" }).ToList());

            Subject.Search("a", 5).Should().HaveCount(5);
        }

        [Test]
        public void should_return_titles_for_aid()
        {
            Mocker.GetMock<IAniDbTitlesRepository>()
                  .Setup(r => r.FindByAniDbId(7525))
                  .Returns(new List<AniDbTitle> { new AniDbTitle { AniDbId = 7525, Title = "Oreimo" } });

            Subject.GetTitles(7525).Should().ContainSingle();
        }
    }
}
