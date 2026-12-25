using System.Drawing.Drawing2D;
using System.Drawing.Internals;
using System.Drawing.Printing;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class CupsPrintBackendSessionTests
{
    [Fact]
    public void TryCreate_NullArguments_ThrowArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => CupsPrintBackendSession.TryCreate(null!, "TestQueue"));
    }

    [Fact]
    public void BeginPage_NullArguments_ThrowArgumentNullException()
    {
        using var document = new PrintDocument();
        using CupsPrintBackendSession? session = CupsPrintBackendSession.TryCreate(document, "TestQueue");
        Assert.NotNull(session);

        var pageSettings = new PageSettings();
        var args = new PrintPageEventArgs(null, new Rectangle(100, 100, 650, 900), new Rectangle(0, 0, 850, 1100), pageSettings);

        Assert.Throws<ArgumentNullException>(() => session.BeginPage(null!, args));
        Assert.Throws<ArgumentNullException>(() => session.BeginPage(document, null!));

        session.CompleteJob(cancelled: true);
    }

    [Theory]
    [InlineData(false, 850, 1100, 100, 100)]
    [InlineData(true, 1100, 850, 50, 75)]
    public void BeginPageAndEndPage_PortraitLandscapeAndOriginAtMargins_RenderAndCancelCleanly(
        bool originAtMargins,
        int pageWidth,
        int pageHeight,
        int marginLeft,
        int marginTop)
    {
        using var document = new PrintDocument
        {
            DocumentName = "TestDocument",
            OriginAtMargins = originAtMargins,
        };
        document.PrinterSettings.Copies = 2;

        using CupsPrintBackendSession? session = CupsPrintBackendSession.TryCreate(document, "TestQueue");
        Assert.NotNull(session);

        var pageSettings = new PageSettings { Landscape = pageWidth > pageHeight };
        var marginBounds = new Rectangle(marginLeft, marginTop, pageWidth - (marginLeft * 2), pageHeight - (marginTop * 2));
        var pageBounds = new Rectangle(0, 0, pageWidth, pageHeight);
        var args = new PrintPageEventArgs(null, marginBounds, pageBounds, pageSettings);

        using (Graphics graphics = session.BeginPage(document, args))
        {
            Assert.NotNull(graphics);
            using Matrix transform = graphics.Transform;
            float expectedOffsetX = originAtMargins ? marginLeft : 0f;
            float expectedOffsetY = originAtMargins ? marginTop : 0f;
            Assert.Equal(expectedOffsetX, transform.OffsetX, precision: 2);
            Assert.Equal(expectedOffsetY, transform.OffsetY, precision: 2);

            using var brush = new SolidBrush(Color.Navy);
            graphics.FillRectangle(brush, 10, 10, 50, 30);
        }

        session.EndPage(args);
        // Calling EndPage again when no page is open is a safe no-op.
        session.EndPage(args);

        // Always cancel before submission so no real CUPS job is sent.
        session.CompleteJob(cancelled: true);
        // Second CompleteJob call is idempotent.
        session.CompleteJob(cancelled: true);
    }

    [Fact]
    public void CompleteJob_WhilePageIsOpenAndSubsequentBeginPage_HandlesLifecycleCorrectly()
    {
        using var document = new PrintDocument();
        using CupsPrintBackendSession? session = CupsPrintBackendSession.TryCreate(document, "TestQueue");
        Assert.NotNull(session);

        var pageSettings = new PageSettings();
        var args = new PrintPageEventArgs(null, new Rectangle(50, 50, 400, 600), new Rectangle(0, 0, 500, 700), pageSettings);

        using (Graphics graphics = session.BeginPage(document, args))
        {
            graphics.Clear(Color.White);
        }

        // CompleteJob(cancelled: true) closes an open page before aborting.
        session.CompleteJob(cancelled: true);

        Assert.Throws<InvalidOperationException>(() => session.BeginPage(document, args));
    }

    [Fact]
    public void Dispose_CalledMultipleTimes_IsIdempotentAndCancelsSafely()
    {
        using var document = new PrintDocument();
        CupsPrintBackendSession? session = CupsPrintBackendSession.TryCreate(document, "TestQueue");
        Assert.NotNull(session);

        session.Dispose();
        session.Dispose();

        var args = new PrintPageEventArgs(null, new Rectangle(0, 0, 100, 100), new Rectangle(0, 0, 100, 100), new PageSettings());
        Assert.Throws<InvalidOperationException>(() => session.BeginPage(document, args));
    }
}
