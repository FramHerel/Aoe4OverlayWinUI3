using System.Net;
using System.Text;
using System.Text.Json;

using Aoe4OverlayWinUI3.Core.Models;
using Aoe4OverlayWinUI3.Core.Services;

namespace Aoe4OverlayWinUI3.Core.Tests.Services;

public class Aoe4ApiServiceTests
{
    // Aoe4ApiService 的单元测试。
    // 通过 StubHttpMessageHandler 拦截 HttpClient 请求并返回预设响应，
    // 测试全程不访问真实网络，只验证服务自身的分支逻辑。

    private const string BaseUrl = "https://aoe4world.com/api/v0/";

    // 场景：查询字符串是数字时，服务应优先请求 players/{id} 接口。
    // 验证请求 URL 正确，且返回的 Player JSON 能正常反序列化。
    [Fact]
    public async Task GetPlayerAsync_NumericId_UsesPlayerEndpoint()
    {
        using var client = CreateClient(request =>
        {
            Assert.Equal($"{BaseUrl}players/1001", request.RequestUri?.AbsoluteUri);
            return JsonResponse(new Player { Name = "Alice", ProfileId = 1001 });
        });
        var service = new Aoe4ApiService(client);

        var player = await service.GetPlayerAsync("1001", TestContext.Current.CancellationToken);

        Assert.NotNull(player);
        Assert.Equal("Alice", player.Name);
        Assert.Equal(1001, player.ProfileId);
    }

    // 场景：数字 ID 请求返回 404 时，服务应自动回退到名称搜索接口。
    // 测试同时记录请求 URL，确认回退顺序和请求次数符合预期。
    [Fact]
    public async Task GetPlayerAsync_NumericIdNotFound_FallsBackToNameSearch()
    {
        var requests = new List<string>();
        // 每收到一个请求就记录一次，后面用来验证回退流程。
        using var client = CreateClient(request =>
        {
            requests.Add(request.RequestUri!.AbsoluteUri);
            // 第一次请求 players/99999 返回 404，触发名称搜索回退。
            if (request.RequestUri.AbsoluteUri == $"{BaseUrl}players/99999")
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            // 第二次请求 players/search，返回名称搜索结果。
            return JsonResponse(new PlayerSearchResponse
            {
                Players = new List<Player>
                {
                    new Player { Name = "Alice", ProfileId = 99999 }
                }
            });
        });
        var service = new Aoe4ApiService(client);

        var player = await service.GetPlayerAsync("99999", TestContext.Current.CancellationToken);

        // 回退后应返回搜索到的玩家，并确认只发起了两次请求。
        Assert.NotNull(player);
        Assert.Equal("Alice", player.Name);
        Assert.Equal(2, requests.Count);
        Assert.Contains(requests, uri => uri.StartsWith($"{BaseUrl}players/search?query=", StringComparison.Ordinal));
    }

    // 场景：空查询字符串应直接返回 null，不发起任何 HTTP 请求。
    // 若服务真的发起了请求，lambda 会抛异常，测试立即失败。
    [Fact]
    public async Task GetPlayerAsync_EmptyQuery_ReturnsNullWithoutRequest()
    {
        using var client = CreateClient(_ => throw new InvalidOperationException("不应发起请求"));
        var service = new Aoe4ApiService(client);

        // 空字符串属于无效查询，服务应返回 null。
        Assert.Null(await service.GetPlayerAsync(string.Empty, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task GetPlayerAsync_ServerError_Throws()
    {
        using var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));
        var service = new Aoe4ApiService(client);

        await Assert.ThrowsAsync<HttpRequestException>(() => service.GetPlayerAsync("Alice", TestContext.Current.CancellationToken));
    }

    // 数字 ID 查询只有明确返回 404 才能回退，避免误绑定同名玩家。
    [Theory]
    [InlineData("500")]
    [InlineData("429")]
    [InlineData("network")]
    [InlineData("timeout")]
    [InlineData("invalid-json")]
    [InlineData("null")]
    public async Task GetPlayerAsync_NumericIdFailure_DoesNotSearchByName(string failure)
    {
        var requests = new List<string>();
        using var client = CreateClient(request =>
        {
            requests.Add(request.RequestUri!.AbsoluteUri);
            return failure switch
            {
                "500" => new HttpResponseMessage(HttpStatusCode.InternalServerError),
                "429" => new HttpResponseMessage(HttpStatusCode.TooManyRequests),
                "network" => throw new HttpRequestException(),
                "timeout" => throw new TaskCanceledException(),
                _ => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(failure, Encoding.UTF8, "application/json")
                }
            };
        });
        var service = new Aoe4ApiService(client);

        var error = await Record.ExceptionAsync(() => service.GetPlayerAsync("1001", TestContext.Current.CancellationToken));
        switch (failure)
        {
            case "timeout":
                Assert.IsAssignableFrom<OperationCanceledException>(error);
                break;
            case "invalid-json":
            case "null":
                Assert.IsAssignableFrom<JsonException>(error);
                break;
            default:
                Assert.IsType<HttpRequestException>(error);
                break;
        }
        Assert.Equal($"{BaseUrl}players/1001", Assert.Single(requests));
    }

    [Fact]
    public async Task SearchPlayerAsync_EmptyResults_ReturnsNull()
    {
        using var client = CreateClient(_ => JsonResponse(new PlayerSearchResponse { Players = [] }));
        var service = new Aoe4ApiService(client);

        Assert.Null(await service.SearchPlayerAsync("Alice", TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("Alice")]
    [InlineData("1001")]
    public async Task SearchPlayerAsync_ServiceFailure_PreservesStatusCode(string query)
    {
        using var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var service = new Aoe4ApiService(client);

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => service.SearchPlayerAsync(query, TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, error.StatusCode);
    }

    [Fact]
    public async Task SearchPlayerAsync_NetworkFailure_HasNoStatusCode()
    {
        using var client = CreateClient(_ => throw new HttpRequestException());
        var service = new Aoe4ApiService(client);

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => service.SearchPlayerAsync("Alice", TestContext.Current.CancellationToken));

        Assert.Null(error.StatusCode);
    }

    [Fact]
    public async Task SearchPlayerAsync_Timeout_PropagatesCancellation()
    {
        using var client = CreateClient(_ => throw new TaskCanceledException());
        var service = new Aoe4ApiService(client);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.SearchPlayerAsync("1001", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SearchPlayerAsync_MissingPlayers_IsNotAnEmptyResult()
    {
        using var client = CreateClient(_ => JsonResponse(new { }));
        var service = new Aoe4ApiService(client);

        await Assert.ThrowsAsync<JsonException>(() => service.SearchPlayerAsync("Alice", TestContext.Current.CancellationToken));
    }

    // 场景：比赛历史接口失败时，服务应抛出异常而不是返回空列表，
    // 让 GamesList 页面能区分“请求失败”与“确实没有比赛”。
    [Fact]
    public async Task GetMatchHistoryAsync_ServerError_Throws()
    {
        using var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));
        var service = new Aoe4ApiService(client);

        await Assert.ThrowsAsync<HttpRequestException>(() => service.GetMatchHistoryAsync("1001", 50, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task GetMatchHistoryAsync_MissingGames_Throws()
    {
        using var client = CreateClient(_ => JsonResponse(new { }));
        var service = new Aoe4ApiService(client);

        await Assert.ThrowsAsync<JsonException>(() => service.GetMatchHistoryAsync("1001", 50, TestContext.Current.CancellationToken));
    }

    // 场景：接口正常返回但玩家没有对局时，服务应返回空列表且不抛异常。
    [Fact]
    public async Task GetMatchHistoryAsync_EmptyGames_ReturnsEmptyList()
    {
        using var client = CreateClient(request =>
        {
            Assert.Equal($"{BaseUrl}players/1001/games?limit=50", request.RequestUri?.AbsoluteUri);
            return JsonResponse(new GamesResponse { Games = new List<GameMatch>() });
        });
        var service = new Aoe4ApiService(client);

        var matches = await service.GetMatchHistoryAsync("1001", 50, TestContext.Current.CancellationToken);

        Assert.Empty(matches);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.NoContent)]
    public async Task GetLastMatchAsync_NoMatch_ReturnsNull(HttpStatusCode status)
    {
        using var client = CreateClient(_ => new HttpResponseMessage(status));
        var service = new Aoe4ApiService(client);

        Assert.Null(await service.GetLastMatchAsync("1001", TestContext.Current.CancellationToken));
    }

    // 请求失败时覆盖层需要保留旧对局，只有明确无对局时才清空。
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task GetLastMatchAsync_RequestFailed_Throws(HttpStatusCode status)
    {
        using var client = CreateClient(_ => new HttpResponseMessage(status));
        var service = new Aoe4ApiService(client);

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => service.GetLastMatchAsync("1001", TestContext.Current.CancellationToken));
        Assert.Equal(status, error.StatusCode);
    }

    [Fact]
    public async Task GetLastMatchAsync_MissingTeams_Throws()
    {
        using var client = CreateClient(_ => JsonResponse(new { game_id = 1 }));
        var service = new Aoe4ApiService(client);

        await Assert.ThrowsAsync<JsonException>(() => service.GetLastMatchAsync("1001", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task GetLastMatchAsync_Cancelled_PropagatesCancellation()
    {
        using var client = CreateClient(_ => throw new OperationCanceledException());
        var service = new Aoe4ApiService(client);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.GetLastMatchAsync("1001", TestContext.Current.CancellationToken));
    }

    // 场景：profileId 为空时直接返回 null，不发起请求。
    [Fact]
    public async Task GetLastMatchAsync_EmptyProfile_ReturnsNullWithoutRequest()
    {
        using var client = CreateClient(_ => throw new InvalidOperationException("不应发起请求"));
        var service = new Aoe4ApiService(client);

        // 空 profileId 属于无效参数，服务应直接返回 null。
        Assert.Null(await service.GetLastMatchAsync(string.Empty, TestContext.Current.CancellationToken));
    }

    // 场景：成功获取最近对局后，服务应调用 SyncActiveStats，
    // 按对局 kind 找到匹配的 ModeDetail 并写入 ActiveStats。
    // 这里同时准备 rm_1v1 和 rm_2v2，验证只同步与 kind 匹配的模式。
    [Fact]
    public async Task GetLastMatchAsync_Success_SyncsActiveStatsByKind()
    {
        // 构造一个包含两种模式的最近对局，当前对局模式是 rm_1v1。
        var match = new LastMatch
        {
            GameId = 1,
            Map = "Altai",
            Kind = "rm_1v1",
            Server = "EU",
            Teams = new List<List<LastMatchPlayer>>
            {
                new List<LastMatchPlayer>
                {
                    new LastMatchPlayer
                    {
                        Name = "Alice",
                        ProfileId = 1001,
                        Civilization = "english",
                        Country = "cn",
                        Modes = new Dictionary<string, ModeDetail>
                        {
                            ["rm_1v1"] = new ModeDetail { RankLevel = "gold" },
                            ["rm_2v2"] = new ModeDetail { RankLevel = "silver" }
                        }
                    }
                },
                new List<LastMatchPlayer> { new() { Name = "Bob", ProfileId = 1002 } }
            }
        };

        using var client = CreateClient(request =>
        {
            Assert.Equal($"{BaseUrl}players/1001/games/last", request.RequestUri?.AbsoluteUri);
            return JsonResponse(match);
        });
        var service = new Aoe4ApiService(client);

        var result = await service.GetLastMatchAsync("1001", TestContext.Current.CancellationToken);

        // ActiveStats 应指向 rm_1v1 的 gold，而不是 rm_2v2 的 silver。
        Assert.NotNull(result);
        Assert.NotNull(result.Teams);
        var player = result.Teams[0][0];
        Assert.Equal("gold", player.ActiveStats?.RankLevel);
    }

    [Fact]
    public async Task CancelledBeforeStart_SkipsAllRequests()
    {
        var requests = 0;
        using var client = CreateClient(_ =>
        {
            requests++;
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var service = new Aoe4ApiService(client);
        var ct = new CancellationToken(canceled: true);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.GetPlayerAsync("1001", ct));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.SearchPlayerAsync("Alice", ct));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.GetMatchHistoryAsync("1001", 50, ct));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.GetLastMatchAsync("1001", ct));
        Assert.Equal(0, requests);
    }

    [Theory]
    [InlineData("profile")]
    [InlineData("name")]
    [InlineData("history")]
    [InlineData("last")]
    public async Task CancelledInFlight_CancelsHttpRequest(string endpoint)
    {
        using var source = new CancellationTokenSource();
        using var client = new HttpClient(new CancelDuringRequestHandler(source));
        var service = new Aoe4ApiService(client);

        Task request = endpoint switch
        {
            "profile" => service.GetPlayerAsync("1001", source.Token),
            "name" => service.SearchPlayerAsync("Alice", source.Token),
            "history" => service.GetMatchHistoryAsync("1001", 50, source.Token),
            _ => service.GetLastMatchAsync("1001", source.Token)
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
    }

    private sealed class CancelDuringRequestHandler(CancellationTokenSource source) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            source.Cancel();
            cancellationToken.ThrowIfCancellationRequested();
            throw new InvalidOperationException("HTTP 请求未收到取消信号");
        }
    }

    // 创建使用 StubHttpMessageHandler 的 HttpClient，
    // responder 回调负责根据请求返回预设的 HttpResponseMessage。
    private static HttpClient CreateClient(Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        return new HttpClient(new StubHttpMessageHandler(responder));
    }

    // 把测试对象序列化成 JSON，并包装成 200 OK 的响应内容。
    private static HttpResponseMessage JsonResponse(object body)
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        };
    }

    // 自定义 HttpMessageHandler，不访问网络，
    // 直接把 responder 的返回值交给 HttpClient 使用。
    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        // 保存响应工厂，后续每个请求都通过它生成响应。
        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        // 同步生成响应并用 Task.FromResult 包装，满足异步调用约定。
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(_responder(request));
        }
    }
}
