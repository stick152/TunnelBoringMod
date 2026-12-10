using Fieldbook;
using Xunit;

namespace Fieldbook.Tests
{
    public class AlertTests
    {
        [Fact]
        public void RaiseOnceUntilCleared()
        {
            var log = new AlertLog();
            Assert.True(log.Raise("bat", Severity.Warning, "low", 1f));
            Assert.False(log.Raise("bat", Severity.Warning, "low", 2f));
            Assert.Single(log.Entries);
            log.Clear("bat");
            Assert.True(log.Raise("bat", Severity.Warning, "low", 3f));
            Assert.Equal(2, log.Entries.Count);
        }

        [Fact]
        public void PostAlwaysAdds()
        {
            var log = new AlertLog();
            log.Post(Severity.Critical, "hit", 1f);
            log.Post(Severity.Critical, "hit", 2f);
            Assert.Equal(2, log.Entries.Count);
        }

        [Fact]
        public void NewestFirstAndCapped()
        {
            var log = new AlertLog();
            for (var i = 0; i < AlertLog.Max + 5; i++)
            {
                log.Post(Severity.Info, "n" + i, i);
            }

            Assert.Equal(AlertLog.Max, log.Entries.Count);
            Assert.Equal("n" + (AlertLog.Max + 4), log.Entries[0].Text);
        }

        [Fact]
        public void UnreadAndWorst()
        {
            var log = new AlertLog();
            Assert.Equal(-1, log.WorstUnread);
            log.Post(Severity.Info, "a", 0);
            log.Post(Severity.Critical, "b", 0);
            log.Post(Severity.Warning, "c", 0);
            Assert.Equal(3, log.Unread);
            Assert.Equal((int)Severity.Critical, log.WorstUnread);
            log.MarkAllRead();
            Assert.Equal(0, log.Unread);
            Assert.Equal(-1, log.WorstUnread);
            log.Post(Severity.Info, "d", 1);
            Assert.Equal((int)Severity.Info, log.WorstUnread);
        }
    }
}
