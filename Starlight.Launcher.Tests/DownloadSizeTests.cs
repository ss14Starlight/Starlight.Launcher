using Robust.Launcher.Api.Models;
using Starlight.Launcher.Services;

namespace Starlight.Launcher.Tests;

public sealed class DownloadSizeTests
{
    [Theory]
    [InlineData("1048576", 1048576L)]
    [InlineData("0", null)]
    [InlineData("-5", null)]
    [InlineData("lots", null)]
    [InlineData(null, null)]
    public void TotalSizeHeader_ParsedOrIgnored(string? header, long? expected)
    {
        using var response = new HttpResponseMessage();
        if (header != null)
            _ = response.Headers.TryAddWithoutValidation("X-Robust-Download-Total-Size", header);

        Assert.Equal(expected, Updater.GetTotalDownloadSize(response));
    }

    [Theory]
    [InlineData(0, 0, 0L, 0L)]
    [InlineData(100, 0, 50L, 150L)]
    [InlineData(100, 120, 50L, 170L)]
    [InlineData(Updater.MaxBlobSize, Updater.MaxBlobSize, 0L, (long)Updater.MaxBlobSize)]
    [InlineData(1, 0, Updater.MaxTotalBlobSize - 1, Updater.MaxTotalBlobSize)]
    public void BlobSize_WithinLimits_AddedToTotal(int length, int compressedLength, long previousTotal, long expected)
        => Assert.Equal(expected, Updater.CheckBlobSize(length, compressedLength, previousTotal));

    [Theory]
    [InlineData(-1, 0, 0L)]
    [InlineData(0, -1, 0L)]
    [InlineData(Updater.MaxBlobSize + 1, 0, 0L)]
    [InlineData(0, Updater.MaxBlobSize + 1, 0L)]
    [InlineData(int.MaxValue, int.MaxValue, 0L)]
    [InlineData(1, 0, Updater.MaxTotalBlobSize)]
    [InlineData(0, 1, Updater.MaxTotalBlobSize)]
    public void BlobSize_OutsideLimits_Rejected(int length, int compressedLength, long previousTotal)
        => _ = Assert.Throws<UpdateException>(
            () => Updater.CheckBlobSize(length, compressedLength, previousTotal));
}
