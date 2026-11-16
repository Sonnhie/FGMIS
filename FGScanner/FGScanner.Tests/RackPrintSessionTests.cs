using FGScanner.UI;
using Xunit;

namespace FGScanner.Tests;

public class RackPrintSessionTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void TryBegin_RequiresRackSelection(string? location)
    {
        var session = new RackPrintSession();
        session.SelectLocation(location!);

        Assert.False(session.TryBegin());
        Assert.False(session.IsPrinting);
    }

    [Fact]
    public void TryBegin_RejectsDuplicateRequestsUntilPreviewCloses()
    {
        var session = new RackPrintSession();
        session.SelectLocation("A1-01");

        Assert.True(session.TryBegin());
        Assert.False(session.TryBegin());
        Assert.True(session.IsSelectionCurrent);
        session.End();
        Assert.False(session.IsPrinting);
        Assert.False(session.IsSelectionCurrent);
        Assert.True(session.TryBegin());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SelectionChangedDuringLoad_InvalidatesPreviewEvenAfterSwitchingBack(bool switchBack)
    {
        var session = new RackPrintSession();
        session.SelectLocation("A1-01");
        Assert.True(session.TryBegin());
        var load = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<bool> CanShowPreviewAfterLoading()
        {
            await load.Task;
            return session.IsSelectionCurrent;
        }

        Task<bool> canShow = CanShowPreviewAfterLoading();
        session.SelectLocation("B1-01");
        if (switchBack)
        {
            session.SelectLocation("A1-01");
        }
        load.SetResult(true);

        Assert.False(await canShow);
        Assert.False(session.TryBegin());
        session.End();
        Assert.True(session.TryBegin());
        Assert.True(session.IsSelectionCurrent);
    }

    [Fact]
    public void ClosingRackDetails_InvalidatesPendingPreview()
    {
        var session = new RackPrintSession();
        session.SelectLocation("A1-01");
        Assert.True(session.TryBegin());

        session.SelectLocation(null!);

        Assert.False(session.IsSelectionCurrent);
        session.End();
        Assert.False(session.TryBegin());
    }
}
