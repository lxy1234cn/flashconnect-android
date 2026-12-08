using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using FlashConnect.Models;
using FlashConnect.Services;
using FlashConnect.Services.Auth;
using FlashConnect.Services.Version;

namespace FlashConnect.Tests;

public class VersionServiceTests
{
    private const string DownloadUrl =
        "https://example.com/download/LCT.apk/";

    private static VersionService CreateService(
        HttpMessageHandler handler,
        string currentVersion = "1.1",
        TimeSpan? timeout = null)
        => new(
            new ApiClient(new NoAuthState(), handler),
            () => currentVersion,
            log: null,
            timeout ?? TimeSpan.FromSeconds(1));

    private static HttpResponseMessage Json<T>(ApiResponse<T> body)
        => new(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(body)
        };

    private static AppVersionResponse VersionData(
        string version, bool forceUpdate = false)
        => new()
        {
            Version = version,
            ForceUpdate = forceUpdate,
            DownloadUrl = DownloadUrl
        };

    [Fact]
    public async Task Normal_Response_Returns_Optional_Update()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(
            Json(new ApiResponse<AppVersionResponse>
            {
                Code = 200,
                Data = VersionData("1.2")
            })));
        var service = CreateService(handler);

        var result = await service.CheckAsync();

        Assert.Equal(VersionCheckStatus.Success, result.Status);
        Assert.Equal(UpdateKind.Optional, result.UpdateKind);
        Assert.Equal("1.1", result.CurrentVersion);
        Assert.Equal("1.2", result.LatestVersion);
        Assert.Equal(DownloadUrl, result.DownloadUrl);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task Equal_Version_Returns_No_Update()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(
            Json(new ApiResponse<AppVersionResponse>
            {
                Code = 200,
                Data = VersionData("1.1", forceUpdate: true)
            })));
        var service = CreateService(handler);

        var result = await service.CheckAsync();

        Assert.Equal(VersionCheckStatus.Success, result.Status);
        Assert.Equal(UpdateKind.None, result.UpdateKind);
        Assert.False(result.IsUpdateAvailable);
    }

    [Fact]
    public async Task Force_Update_Is_Reported_When_Server_Is_Newer()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(
            Json(new ApiResponse<AppVersionResponse>
            {
                Code = 200,
                Data = VersionData("1.2", forceUpdate: true)
            })));
        var service = CreateService(handler);

        var result = await service.CheckAsync();

        Assert.Equal(VersionCheckStatus.Success, result.Status);
        Assert.Equal(UpdateKind.Forced, result.UpdateKind);
        Assert.True(result.IsUpdateAvailable);
    }

    [Fact]
    public async Task Forced_Update_With_Invalid_Url_Remains_Forced()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(
            Json(new ApiResponse<AppVersionResponse>
            {
                Code = 200,
                Data = new AppVersionResponse
                {
                    Version = "1.2",
                    ForceUpdate = true,
                    DownloadUrl = ""
                }
            })));
        var service = CreateService(handler);

        var result = await service.CheckAsync();

        Assert.Equal(VersionCheckStatus.Success, result.Status);
        Assert.Equal(UpdateKind.Forced, result.UpdateKind);
        Assert.Equal("", result.DownloadUrl);
    }

    [Fact]
    public async Task Timeout_Ends_Wait_And_Returns_Timeout()
    {
        var handler = new StubHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(
                TimeSpan.FromSeconds(5), cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var service = CreateService(
            handler, timeout: TimeSpan.FromMilliseconds(80));

        var stopwatch = Stopwatch.StartNew();
        var result = await service.CheckAsync();
        stopwatch.Stop();

        Assert.Equal(VersionCheckStatus.Timeout, result.Status);
        Assert.True(
            stopwatch.Elapsed < TimeSpan.FromSeconds(2),
            $"超时等待过长: {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task Network_Exception_Returns_NetworkError()
    {
        var handler = new StubHandler((_, _) =>
            Task.FromException<HttpResponseMessage>(
                new HttpRequestException("network")));
        var service = CreateService(handler);

        var result = await service.CheckAsync();

        Assert.Equal(VersionCheckStatus.NetworkError, result.Status);
    }

    [Fact]
    public async Task Http_Error_Returns_HttpError()
    {
        var handler = new StubHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(
                HttpStatusCode.InternalServerError)
            {
                Content = new StringContent("server error")
            }));
        var service = CreateService(handler);

        var result = await service.CheckAsync();

        Assert.Equal(VersionCheckStatus.HttpError, result.Status);
        Assert.Contains("HTTP 500", result.ErrorMessage);
    }

    [Fact]
    public async Task Invalid_Json_Returns_InvalidResponse()
    {
        var handler = new StubHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "not-json", Encoding.UTF8, "application/json")
            }));
        var service = CreateService(handler);

        var result = await service.CheckAsync();

        Assert.Equal(VersionCheckStatus.InvalidResponse, result.Status);
    }

    [Fact]
    public async Task Business_Error_Returns_BusinessError_With_Message()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(
            Json(new ApiResponse<AppVersionResponse>
            {
                Code = 500,
                Msg = "服务端拒绝"
            })));
        var service = CreateService(handler);

        var result = await service.CheckAsync();

        Assert.Equal(VersionCheckStatus.BusinessError, result.Status);
        Assert.Equal("服务端拒绝", result.ErrorMessage);
    }

    [Fact]
    public async Task Null_Data_Returns_InvalidResponse()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(
            Json(new ApiResponse<AppVersionResponse> { Code = 200 })));
        var service = CreateService(handler);

        var result = await service.CheckAsync();

        Assert.Equal(VersionCheckStatus.InvalidResponse, result.Status);
    }

    [Fact]
    public async Task Invalid_Current_Version_Does_Not_Call_Api()
    {
        var handler = new StubHandler((_, _) =>
            Task.FromResult(Json(new ApiResponse<AppVersionResponse>
            {
                Code = 200,
                Data = VersionData("1.2")
            })));
        var service = CreateService(handler, currentVersion: "abc");

        var result = await service.CheckAsync();

        Assert.Equal(VersionCheckStatus.InvalidResponse, result.Status);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task Caller_Cancellation_Is_Not_Reported_As_Timeout()
    {
        var handler = new StubHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(
                TimeSpan.FromSeconds(5), cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var service = CreateService(handler);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.CheckAsync(cts.Token));
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<
            HttpRequestMessage,
            CancellationToken,
            Task<HttpResponseMessage>> _handler;

        public StubHandler(
            Func<HttpRequestMessage, CancellationToken,
                Task<HttpResponseMessage>> handler)
        {
            _handler = handler;
        }

        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Calls++;
            return _handler(request, cancellationToken);
        }
    }

    private sealed class NoAuthState : IAuthStateService
    {
        public AuthSnapshot Snapshot { get; } =
            new(AuthStatus.Unauthenticated, null, null, 0);

        public string? Token => null;

        public bool IsAuthenticated => false;

        public event AuthChangedHandler? AuthChanged
        {
            add { }
            remove { }
        }

        public event Action<long>? AuthenticationRequired
        {
            add { }
            remove { }
        }

        public Task InitializeAsync(
            CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task SignInAsync(
            string token,
            CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task SignOutAsync(
            CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<AuthInvalidationResult> HandleUnauthorizedAsync(
            long observedEpoch)
            => Task.FromResult(
                new AuthInvalidationResult(false, false, observedEpoch));

        public bool IsAuthenticationRequiredCurrent(long invalidationEpoch)
            => false;
    }
}
