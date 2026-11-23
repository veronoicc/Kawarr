using System;
using System.Collections.Generic;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.TPL;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Lifecycle;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MetadataSource.AniDb
{
    [TestFixture]
    public class AniDbUdpClientFixture : CoreTest<AniDbUdpClient>
    {
        private List<string> _sent;
        private Queue<string> _replies;

        [SetUp]
        public void Setup()
        {
            _sent = new List<string>();
            _replies = new Queue<string>();

            Mocker.GetMock<IConfigService>().SetupGet(c => c.AniDbUsername).Returns("user");
            Mocker.GetMock<IConfigService>().SetupGet(c => c.AniDbPassword).Returns("p&ss");

            Mocker.GetMock<IAniDbUdpTransport>()
                  .Setup(t => t.Exchange(It.IsAny<string>()))
                  .Returns<string>(r =>
                  {
                      _sent.Add(r);
                      return _replies.Dequeue();
                  });
        }

        private void Reply(params string[] replies)
        {
            foreach (var reply in replies)
            {
                _replies.Enqueue(reply);
            }
        }

        [Test]
        public void should_auth_then_file_lookup()
        {
            Reply("200 abc123 LOGIN ACCEPTED", "220 FILE\n11|7525|126577|42\n");

            var info = Subject.IdentifyFile(1234, "ed2khash");

            info.Should().BeEquivalentTo(new AniDbFileInfo { Fid = 11, Aid = 7525, Eid = 126577, Gid = 42 });
            _sent.Should().HaveCount(2);
            _sent[0].Should().Be("AUTH user=user&pass=p&amp;ss&protover=3&client=kawarrudp&clientver=1&enc=UTF-8");
            _sent[1].Should().Be("FILE size=1234&ed2k=ed2khash&fmask=7000000000&amask=00000000&s=abc123");
        }

        [Test]
        public void should_send_special_characters_literally_except_ampersand_and_newline()
        {
            Mocker.GetMock<IConfigService>().SetupGet(c => c.AniDbPassword).Returns("p@ss!\nx");
            Reply("200 abc123 LOGIN ACCEPTED", "320 NO SUCH FILE");

            Subject.IdentifyFile(1, "a");

            _sent[0].Should().Contain("&pass=p@ss!<br />x&");
        }

        [Test]
        public void should_reuse_session_for_second_lookup()
        {
            Reply("200 abc123 LOGIN ACCEPTED", "220 FILE\n1|2|3|4", "220 FILE\n5|6|7|8");

            Subject.IdentifyFile(1, "a");
            Subject.IdentifyFile(2, "b").Aid.Should().Be(6);

            _sent.Should().HaveCount(3);
        }

        [Test]
        public void should_return_null_on_320()
        {
            Reply("200 abc123 LOGIN ACCEPTED", "320 NO SUCH FILE");

            Subject.IdentifyFile(1234, "ed2khash").Should().BeNull();
        }

        [Test]
        public void should_reauth_on_501()
        {
            Reply("200 s1 LOGIN ACCEPTED", "501 LOGIN FIRST", "200 s2 LOGIN ACCEPTED", "220 FILE\n1|2|3|4");

            Subject.IdentifyFile(1234, "ed2khash").Aid.Should().Be(2);

            _sent.Should().HaveCount(4);
            _sent[3].Should().EndWith("&s=s2");
        }

        [Test]
        public void should_wait_4s_between_packets()
        {
            Reply("200 abc123 LOGIN ACCEPTED", "320 NO SUCH FILE");

            Subject.IdentifyFile(1234, "ed2khash");

            Mocker.GetMock<IRateLimitService>()
                  .Verify(r => r.WaitAndPulse("anidb-udp", TimeSpan.FromMilliseconds(4000)), Times.Exactly(2));
        }

        [Test]
        public void should_backoff_on_555()
        {
            Reply("200 abc123 LOGIN ACCEPTED", "555 BANNED");

            Action act = () => Subject.IdentifyFile(1234, "ed2khash");

            act.Should().Throw<AniDbBannedException>();
            Mocker.GetMock<IConfigService>()
                  .VerifySet(c => c.AniDbBannedUntil = It.Is<DateTime>(d => d > DateTime.UtcNow.AddHours(23) && d < DateTime.UtcNow.AddHours(25)), Times.Once());
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_not_send_after_another_caller_triggered_a_ban()
        {
            var banned = DateTime.MinValue;
            Mocker.GetMock<IConfigService>().SetupGet(c => c.AniDbBannedUntil).Returns(() => banned);
            Mocker.GetMock<IConfigService>().SetupSet(c => c.AniDbBannedUntil = It.IsAny<DateTime>()).Callback<DateTime>(d => banned = d);
            Reply("200 abc123 LOGIN ACCEPTED", "555 BANNED");

            Action first = () => Subject.IdentifyFile(1, "a");
            Action second = () => Subject.IdentifyFile(2, "b");

            first.Should().Throw<AniDbBannedException>();
            second.Should().Throw<AniDbBannedException>();
            _sent.Should().HaveCount(2);
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_not_send_anything_while_banned()
        {
            Mocker.GetMock<IConfigService>().SetupGet(c => c.AniDbBannedUntil).Returns(DateTime.UtcNow.AddHours(5));

            Action act = () => Subject.IdentifyFile(1234, "ed2khash");

            act.Should().Throw<AniDbBannedException>();
            _sent.Should().BeEmpty();
        }

        [Test]
        public void should_throw_not_configured_when_username_empty()
        {
            Mocker.GetMock<IConfigService>().SetupGet(c => c.AniDbUsername).Returns(string.Empty);

            Action act = () => Subject.IdentifyFile(1234, "ed2khash");

            act.Should().Throw<AniDbNotConfiguredException>();
            _sent.Should().BeEmpty();
        }

        [Test]
        public void should_logout_before_dropping_an_idle_session()
        {
            Reply("200 s1 LOGIN ACCEPTED", "320 NO SUCH FILE");
            Subject.IdentifyFile(1, "a");

            Subject.SessionIdleLimit = TimeSpan.FromTicks(-1);
            Reply("203 LOGGED OUT", "200 s2 LOGIN ACCEPTED", "320 NO SUCH FILE");
            Subject.IdentifyFile(2, "b");

            _sent[2].Should().Be("LOGOUT s=s1");
            _sent[3].Should().StartWith("AUTH ");
        }

        [Test]
        public void should_logout_on_shutdown_when_session_open()
        {
            Reply("200 s1 LOGIN ACCEPTED", "320 NO SUCH FILE", "203 LOGGED OUT");
            Subject.IdentifyFile(1, "a");

            Subject.Handle(new ApplicationShutdownRequested());

            _sent[2].Should().Be("LOGOUT s=s1");
        }

        [Test]
        public void should_not_logout_on_shutdown_without_session()
        {
            Subject.Handle(new ApplicationShutdownRequested());

            _sent.Should().BeEmpty();
        }
    }
}
