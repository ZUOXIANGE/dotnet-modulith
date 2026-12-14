using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DotNetModulith.Abstractions.Results;
using DotNetModulith.IntegrationTests.Fixtures;
using FluentAssertions;
using Xunit;

namespace DotNetModulith.IntegrationTests;

[Collection("Api collection")]
public sealed class MembersApiTests : IClassFixture<ApiWebApplicationFactory>
{
    private readonly ApiWebApplicationFactory _factory;

    public MembersApiTests(ApiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task CreateMember_ShouldReturnMemberDetails()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var memberId = await ApiTestClient.CreateMemberAsync(client, "集成测试会员", ct);

        var response = await client.GetAsync($"/api/members/{memberId}", ct);
        var body = await ApiTestClient.ReadJsonAsync(response, ct);

        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Common.Success);
        body["data"]!["name"]!.GetValue<string>().Should().Be("集成测试会员");
        body["data"]!["status"]!.GetValue<string>().Should().Be("Active");
        body["data"]!["maxBorrowCount"]!.GetValue<int>().Should().Be(5);
    }

    [Fact]
    public async Task CreateMember_WithDuplicatePhone_ShouldReturnBusinessCode()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var suffix = Guid.NewGuid().ToString("N")[..9];
        var phone = $"13{suffix}";

        var first = await client.PostAsJsonAsync("/api/members", NewMember(phone, suffix), ct);
        ApiTestClient.CodeOf(await ApiTestClient.ReadJsonAsync(first, ct))
            .Should().Be(ApiCodes.Common.Success);

        var second = await client.PostAsJsonAsync("/api/members", NewMember(phone, suffix), ct);
        var body = await ApiTestClient.ReadJsonAsync(second, ct);

        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Member.PhoneAlreadyExists);
    }

    [Fact]
    public async Task CreateMember_WithInvalidMembershipType_ShouldReturnBusinessCode()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var suffix = Guid.NewGuid().ToString("N")[..9];
        var payload = new
        {
            Name = "非法类型会员",
            Phone = $"13{suffix}",
            Email = $"invalid-{suffix}@modulith.local",
            Address = string.Empty,
            MembershipType = "NotAType",
            JoinDate = DateOnly.FromDateTime(DateTime.UtcNow)
        };

        var response = await client.PostAsJsonAsync("/api/members", payload, ct);
        var body = await ApiTestClient.ReadJsonAsync(response, ct);

        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Member.InvalidMembershipType);
    }

    [Fact]
    public async Task GetMembers_WithKeyword_ShouldFilterByName()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var marker = Guid.NewGuid().ToString("N")[..8];
        await ApiTestClient.CreateMemberAsync(client, $"关键字会员-{marker}", ct);
        await ApiTestClient.CreateMemberAsync(client, "无关会员", ct);

        var response = await client.GetAsync($"/api/members?keyword={Uri.EscapeDataString(marker)}", ct);
        var body = await ApiTestClient.ReadJsonAsync(response, ct);

        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Common.Success);
        body["data"]!["total"]!.GetValue<int>().Should().Be(1);

        var items = body["data"]!["items"]!.AsArray();
        items.Should().HaveCount(1);
        items[0]!["name"]!.GetValue<string>().Should().Contain(marker);
    }

    [Fact]
    public async Task SuspendAndActivateMember_ShouldToggleStatus()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var memberId = await ApiTestClient.CreateMemberAsync(client, "停用测试会员", ct);

        var suspend = await client.PostAsync($"/api/members/{memberId}/suspend", null, ct);
        ApiTestClient.CodeOf(await ApiTestClient.ReadJsonAsync(suspend, ct))
            .Should().Be(ApiCodes.Common.Success);

        var afterSuspend = await ApiTestClient.ReadJsonAsync(await client.GetAsync($"/api/members/{memberId}", ct), ct);
        afterSuspend["data"]!["status"]!.GetValue<string>().Should().Be("Suspended");

        var activate = await client.PostAsync($"/api/members/{memberId}/activate", null, ct);
        ApiTestClient.CodeOf(await ApiTestClient.ReadJsonAsync(activate, ct))
            .Should().Be(ApiCodes.Common.Success);

        var afterActivate = await ApiTestClient.ReadJsonAsync(await client.GetAsync($"/api/members/{memberId}", ct), ct);
        afterActivate["data"]!["status"]!.GetValue<string>().Should().Be("Active");
    }

    [Fact]
    public async Task GetMember_WithUnknownId_ShouldReturnMemberNotFoundCode()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var response = await client.GetAsync($"/api/members/{Guid.NewGuid()}", ct);
        var body = await ApiTestClient.ReadJsonAsync(response, ct);

        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Member.NotFound);
    }

    private static object NewMember(string phone, string suffix) => new
    {
        Name = "重复手机号会员",
        Phone = phone,
        Email = $"dup-{suffix}@modulith.local",
        Address = string.Empty,
        MembershipType = "Student",
        JoinDate = DateOnly.FromDateTime(DateTime.UtcNow)
    };
}
