using System.Net;
using System.Net.Http.Json;
using FlashConnect.Models;
using FlashConnect.Services;
using FlashConnect.Services.Auth;

namespace FlashConnect.Tests;

public class ApiClientTests
{
    private static readonly DateTimeOffset Expiry =
        DateTimeOffset.UtcNow.AddHours(1);

    [Fact]
    public async Task Protected_Http401_Invalidates_With_ObservedEpoch()
    {
        var auth = new RecordingAuthState();
        var handler = new StubHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.Unauthorized));
        var api = new ApiClient(auth, handler);

        var result = await api.GetProfileAsync();

        Assert.Null(result);
        Assert.Equal(1, auth.UnauthorizedCount);
        Assert.Equal(auth.InitialEpoch, auth.ObservedEpoch);
    }

    [Fact]
    public async Task Protected_BodyCode401_Invalidates()
    {
        var auth = new RecordingAuthState();
        var handler = new StubHandler(_ => Json(new ApiResponse<AccountDto>
        {
            Code = 401,
            Msg = "未登录"
        }));
        var api = new ApiClient(auth, handler);

        var result = await api.GetProfileAsync();

        Assert.Null(result);
        Assert.Equal(1, auth.UnauthorizedCount);
    }

    [Fact]
    public async Task Protected_BusinessError_DoesNotInvalidate()
    {
        var auth = new RecordingAuthState();
        var handler = new StubHandler(_ => Json(new ApiResponse<AccountDto>
        {
            Code = 400,
            Msg = "业务错误"
        }));
        var api = new ApiClient(auth, handler);

        var result = await api.GetProfileAsync();

        Assert.NotNull(result);
        Assert.Equal(400, result!.Code);
        Assert.Equal(0, auth.UnauthorizedCount);
    }

    [Fact]
    public async Task Public_Login_BodyCode401_IsBusinessError()
    {
        var auth = new RecordingAuthState();
        var handler = new StubHandler(_ => Json(new ApiResponse<string>
        {
            Code = 401,
            Msg = "用户名或密码错误"
        }));
        var api = new ApiClient(auth, handler);

        var result = await api.LoginAsync("user", "wrong");

        Assert.NotNull(result);
        Assert.Equal(401, result!.Code);
        Assert.Equal(0, auth.UnauthorizedCount);
    }

    [Fact]
    public async Task Public_Packages_BodyCode401_DoesNotInvalidate()
    {
        var auth = new RecordingAuthState();
        var handler = new StubHandler(_ => Json(
            new ApiResponse<List<PackageDto>>
            {
                Code = 401,
                Msg = "未登录"
            }));
        var api = new ApiClient(auth, handler);

        var result = await api.GetPackagesAsync();

        Assert.NotNull(result);
        Assert.Equal(401, result!.Code);
        Assert.Equal(0, auth.UnauthorizedCount);
    }

    [Fact]
    public async Task Protected_Request_Carries_Current_Token()
    {
        var auth = new RecordingAuthState();
        string? sentToken = null;
        var handler = new StubHandler(request =>
        {
            sentToken = request.Headers.Authorization?.Parameter;
            return Json(new ApiResponse<AccountDto> { Code = 200 });
        });
        var api = new ApiClient(auth, handler);

        await api.GetProfileAsync();

        Assert.Equal("test-token", sentToken);
    }

    private static HttpResponseMessage Json<T>(ApiResponse<T> body)
        => new(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(body)
        };

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _handler;

        public StubHandler(
            Func<HttpRequestMessage, HttpResponseMessage> handler)
        {
            _handler = handler;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
            => Task.FromResult(_handler(request));
    }

    private sealed class RecordingAuthState : IAuthStateService
    {
        public AuthSnapshot Snapshot { get; private set; } =
            new(AuthStatus.Authenticated, "test-token", Expiry, 7);

        public long InitialEpoch => 7;

        public int UnauthorizedCount { get; private set; }
        public long? ObservedEpoch { get; private set; }

        public string? Token => Snapshot.Token;
        public bool IsAuthenticated =>
            Snapshot.Status == AuthStatus.Authenticated;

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
        {
            Snapshot = Snapshot with
            {
                Status = AuthStatus.Authenticated,
                Token = token,
                Epoch = Snapshot.Epoch + 1
            };
            return Task.CompletedTask;
        }

        public Task SignOutAsync(
            CancellationToken cancellationToken = default)
        {
            Snapshot = Snapshot with
            {
                Status = AuthStatus.Unauthenticated,
                Token = null,
                Epoch = Snapshot.Epoch + 1
            };
            return Task.CompletedTask;
        }

        public Task<AuthInvalidationResult> HandleUnauthorizedAsync(
            long observedEpoch)
        {
            UnauthorizedCount++;
            ObservedEpoch = observedEpoch;

            Snapshot = Snapshot with
            {
                Status = AuthStatus.Unauthenticated,
                Token = null,
                Epoch = observedEpoch + 1
            };

            return Task.FromResult(
                new AuthInvalidationResult(true, false, observedEpoch));
        }

        public bool IsAuthenticationRequiredCurrent(long invalidationEpoch)
            => Snapshot.Status == AuthStatus.Unauthenticated &&
               Snapshot.Epoch == invalidationEpoch;
    }
}
