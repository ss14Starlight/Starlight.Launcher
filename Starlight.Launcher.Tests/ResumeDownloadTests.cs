using System.Net;
using System.Net.Http.Headers;
using Robust.Launcher.Api.Models;
using Robust.Launcher.Api.Utility;

namespace Starlight.Launcher.Tests;

public sealed class ResumeDownloadTests
{
    private static readonly byte[] _file = [.. Enumerable.Range(0, 1000).Select(i => (byte)i)];

    private static async Task<byte[]> Download(byte[] partial, Func<long?, HttpResponseMessage> respond, long maxSize = long.MaxValue, Type? error = null)
    {
        using var http = new HttpClient(new Handler(respond));
        await using var stream = new MemoryStream();
        stream.Write(partial);

        var download = http.ResumeDownloadToStream("https://server.example/client.zip", stream, cancel: TestContext.Current.CancellationToken, maxSize: maxSize);
        if (error is null)
            await download;
        else
            _ = await Assert.ThrowsAsync(error, () => download);

        return stream.ToArray();
    }

    private static HttpResponseMessage Full() => new(HttpStatusCode.OK) { Content = new ByteArrayContent(_file) };

    private static HttpResponseMessage Part(long from)
    {
        var content = new ByteArrayContent(_file[(int)from..]);
        content.Headers.ContentRange = new ContentRangeHeaderValue(from, _file.Length - 1, _file.Length);
        return new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = content };
    }

    [Fact]
    public async Task OnlyMissingPart_IsRequested()
    {
        Assert.Equal(_file, await Download([], offset =>
        {
            Assert.Null(offset);
            return Full();
        }));
        Assert.Equal(_file, await Download(_file[..300], offset => Part(offset!.Value)));
    }

    [Fact]
    public async Task ServerWithoutRanges_StartsOver()
        => Assert.Equal(_file, await Download([1, 2, 3], _ => Full()));

    [Fact]
    public async Task CompleteFile_IsLeftAlone()
        => Assert.Equal(_file, await Download(_file, _ => new HttpResponseMessage(HttpStatusCode.RequestedRangeNotSatisfiable)));

    [Fact]
    public async Task WrongRange_DropsPartialFile()
        => Assert.Empty(await Download(_file[..300], _ => Part(200), error: typeof(HttpRequestException)));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TooLargeFile_IsRejected(bool hasLength)
    {
        var result = await Download(
            _file[..300],
            offset =>
            {
                var response = Part(offset!.Value);
                if (!hasLength)
                {
                    var content = new StreamContent(new UnknownLengthStream(_file[300..]));
                    content.Headers.ContentRange = response.Content.Headers.ContentRange;
                    response.Content = content;
                }

                return response;
            },
            _file.Length - 1,
            typeof(UpdateException));

        Assert.True(result.Length < _file.Length);
    }

    private sealed class Handler(Func<long?, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(respond(request.Headers.Range?.Ranges.Single().From));
    }

    private sealed class UnknownLengthStream(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;
    }
}
