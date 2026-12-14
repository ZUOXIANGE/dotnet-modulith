using System.Net;
using DotNetModulith.Abstractions.Results;
using DotNetModulith.IntegrationTests.Fixtures;
using FluentAssertions;
using Xunit;

namespace DotNetModulith.IntegrationTests;

/// <summary>
/// 统一响应契约测试：框架层产生的状态码必须归一化为 HTTP 200 + 业务码，
/// 且响应头 X-Biz-Code 必须与响应体 code 一致；健康检查端点则保留真实状态码供编排器判断。
/// </summary>
[Collection("Api collection")]
public sealed class ResponseEnvelopeTests : IClassFixture<ApiWebApplicationFactory>
{
    private readonly ApiWebApplicationFactory _factory;

    public ResponseEnvelopeTests(ApiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task UnknownRoute_ShouldReturnOkWithNotFoundCode()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var response = await client.GetAsync("/api/this-route-does-not-exist", ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ApiTestClient.ReadJsonAsync(response, ct);
        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Common.NotFound);
    }

    [Fact]
    public async Task UnsupportedMethod_ShouldReturnOkWithValidationFailedCode()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var response = await client.PatchAsync("/api/members", null, ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ApiTestClient.ReadJsonAsync(response, ct);
        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Common.ValidationFailed);
    }

    [Fact]
    public async Task InvalidModelState_ShouldReturnOkWithValidationFailedCode()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        // BorrowDays 超出 [1, 60] 范围，触发 DataAnnotations 校验失败
        var response = await client.PostAsJsonAsync(
            "/api/borrowings/borrow",
            new { BookId = Guid.NewGuid(), MemberId = Guid.NewGuid(), BorrowDays = 999 },
            ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ApiTestClient.ReadJsonAsync(response, ct);
        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Common.ValidationFailed);
        body["data"]!["errors"].Should().NotBeNull();
    }

    [Fact]
    public async Task SuccessfulResponse_ShouldCarrySuccessBizCodeHeader()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var response = await client.GetAsync("/api/books", ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        ApiTestClient.AssertBizCodeHeader(response, ApiCodes.Common.Success);

        var body = await ApiTestClient.ReadJsonAsync(response, ct);
        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Common.Success);
    }

    [Fact]
    public async Task RequestWithoutToken_ShouldReturnOkWithUnauthorizedCode()
    {
        var ct = TestContext.Current.CancellationToken;
        await _factory.InitializeUsersModuleAsync();

        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/members", ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ApiTestClient.ReadJsonAsync(response, ct);
        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Common.Unauthorized);
    }
}
