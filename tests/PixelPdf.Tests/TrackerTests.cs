using PixelPdf.Data;

namespace PixelPdf.Tests;

public sealed class TrackerTests
{
    static (int, double, double, int)[] Whole(int page, int words = 120) => [(page, 0, 1, words)];

    [Fact]
    public void APageCountsOnlyAfterEnoughTime()
    {
        var tracker = new Tracker(new(), 10);
        for (var second = 0; second < 9; second++)
            tracker.Look(1, Whole(0));
        Assert.Equal(0, tracker.Done);
        tracker.Look(1, Whole(0));
        Assert.Equal((1, "10%"), (tracker.Done, tracker.Percent));
    }

    [Fact]
    public void APageThatWasNotSeenToItsEndDoesNotCount()
    {
        var tracker = new Tracker(new(), 10);
        for (var second = 0; second < 60; second++)
            tracker.Look(1, [(0, 0, 0.6, 120)]);
        Assert.Equal(0, tracker.Done);
        tracker.Look(1, [(0, 0.5, 1, 120)]);
        Assert.Equal(1, tracker.Done);
    }

    [Fact]
    public void ScrollingPastDoesNotCount()
    {
        var tracker = new Tracker(new(), 100);
        for (var page = 0; page < 100; page++)
            tracker.Look(0.5, Whole(page));
        Assert.Equal(0, tracker.Done);
    }

    [Fact]
    public void TimeIsSharedBetweenThePagesOnScreen()
    {
        var tracker = new Tracker(new(), 10);
        for (var second = 0; second < 10; second++)
            tracker.Look(1, [(0, 0, 1, 120), (1, 0, 1, 120)]);
        Assert.Equal(0, tracker.Done);
        for (var second = 0; second < 10; second++)
            tracker.Look(1, [(0, 0, 1, 120), (1, 0, 1, 120)]);
        Assert.Equal(2, tracker.Done);
    }

    [Fact]
    public void ProgressIsRememberedWithTheBook()
    {
        var book = new Book();
        new Tracker(book, 50).Set(3, 7, true);
        new Tracker(book, 50).Set(20, 20, true);
        Assert.Equal("3-7,20", book.Read);
        var again = new Tracker(book, 50);
        Assert.Equal((6, true, false), (again.Done, again.IsRead(5), again.IsRead(8)));
        Assert.Equal(2, again.DoneBetween(6, 20));
        again.Restart();
        Assert.Equal(("", "0%"), (book.Read, again.Percent));
    }

    [Theory]
    [InlineData(0, 400, "0%")]
    [InlineData(1, 613, "0.1%")]
    [InlineData(1, 400, "0.2%")]
    [InlineData(20, 400, "5%")]
    [InlineData(39, 400, "9.7%")]
    [InlineData(200, 400, "50%")]
    [InlineData(399, 400, "99%")]
    [InlineData(400, 400, "100%")]
    public void ThePercentageIsNeverMoreThanTheTruth(int done, int all, string percent) => Assert.Equal(percent, Tracker.Of(done, all));
}
