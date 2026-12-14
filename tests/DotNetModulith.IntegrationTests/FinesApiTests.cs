using System.Net.Http.Json;
using DotNetModulith.Abstractions.Results;
using DotNetModulith.IntegrationTests.Fixtures;
using FluentAssertions;
using Xunit;

namespace DotNetModulith.IntegrationTests;

[Collection("Api collection")]
public sealed class FinesApiTests : IClassFixture<ApiWebApplicationFactory>
{
    private readonly ApiWebApplicationFactory _factory;

    public FinesApiTests(ApiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task CreateFine_ShouldReturnUnpaidFine()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var memberId = await ApiTestClient.CreateMemberAsync(client, "罚款测试会员", ct);

        var response = await client.PostAsJsonAsync(
            "/api/fines",
            new
            {
                MemberId = memberId,
                BorrowingRecordId = (Guid?)null,
                Amount = 12.50m,
                Reason = "Overdue"
            },
            ct);

        var body = await ApiTestClient.ReadJsonAsync(response, ct);
        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Common.Success);
        body["data"]!["status"]!.GetValue<string>().Should().Be("Unpaid");
        body["data"]!["amount"]!.GetValue<decimal>().Should().Be(12.50m);
        body["data"]!["reason"]!.GetValue<string>().Should().Be("Overdue");
        body["data"]!["memberName"]!.GetValue<string>().Should().Be("罚款测试会员");
    }

    [Fact]
    public async Task CreateFine_WithInvalidReason_ShouldReturnBusinessCode()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var memberId = await ApiTestClient.CreateMemberAsync(client, "非法原因会员", ct);

        var response = await client.PostAsJsonAsync(
            "/api/fines",
            new
            {
                MemberId = memberId,
                BorrowingRecordId = (Guid?)null,
                Amount = 10m,
                Reason = "NotAReason"
            },
            ct);
        var body = await ApiTestClient.ReadJsonAsync(response, ct);

        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Fine.InvalidReason);
    }

    [Fact]
    public async Task CreateFine_WithNonPositiveAmount_ShouldReturnBusinessCode()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var memberId = await ApiTestClient.CreateMemberAsync(client, "零金额会员", ct);

        var response = await client.PostAsJsonAsync(
            "/api/fines",
            new
            {
                MemberId = memberId,
                BorrowingRecordId = (Guid?)null,
                Amount = 0m,
                Reason = "Overdue"
            },
            ct);
        var body = await ApiTestClient.ReadJsonAsync(response, ct);

        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Fine.InvalidAmount);
    }

    [Fact]
    public async Task PayFine_ShouldMarkFineAsPaid()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var memberId = await ApiTestClient.CreateMemberAsync(client, "支付测试会员", ct);
        var fineId = await CreateFineAsync(client, memberId, 8m, ct);

        var pay = await client.PostAsync($"/api/fines/{fineId}/pay", null, ct);
        ApiTestClient.CodeOf(await ApiTestClient.ReadJsonAsync(pay, ct)).Should().Be(ApiCodes.Common.Success);

        var details = await ApiTestClient.ReadJsonAsync(await client.GetAsync($"/api/fines/{fineId}", ct), ct);
        details["data"]!["status"]!.GetValue<string>().Should().Be("Paid");
        details["data"]!["paidAt"].Should().NotBeNull();
    }

    [Fact]
    public async Task PayFine_Twice_ShouldReturnBusinessCode()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var memberId = await ApiTestClient.CreateMemberAsync(client, "重复支付会员", ct);
        var fineId = await CreateFineAsync(client, memberId, 8m, ct);

        await client.PostAsync($"/api/fines/{fineId}/pay", null, ct);

        var second = await client.PostAsync($"/api/fines/{fineId}/pay", null, ct);
        var body = await ApiTestClient.ReadJsonAsync(second, ct);

        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Fine.InvalidStatusForPay);
    }

    [Fact]
    public async Task WaiveFine_AfterPaid_ShouldReturnBusinessCode()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var memberId = await ApiTestClient.CreateMemberAsync(client, "减免测试会员", ct);
        var fineId = await CreateFineAsync(client, memberId, 8m, ct);

        await client.PostAsync($"/api/fines/{fineId}/pay", null, ct);

        var waive = await client.PostAsync($"/api/fines/{fineId}/waive", null, ct);
        var body = await ApiTestClient.ReadJsonAsync(waive, ct);

        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Fine.InvalidStatusForWaive);
    }

    [Fact]
    public async Task GetFines_WithKeyword_ShouldMatchMemberName()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var marker = Guid.NewGuid().ToString("N")[..8];
        var matchedMemberId = await ApiTestClient.CreateMemberAsync(client, $"关键字罚款会员-{marker}", ct);
        var otherMemberId = await ApiTestClient.CreateMemberAsync(client, "无关罚款会员", ct);

        await CreateFineAsync(client, matchedMemberId, 5m, ct);
        await CreateFineAsync(client, otherMemberId, 5m, ct);

        var response = await client.GetAsync($"/api/fines?keyword={Uri.EscapeDataString(marker)}", ct);
        var body = await ApiTestClient.ReadJsonAsync(response, ct);

        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Common.Success);
        body["data"]!["total"]!.GetValue<int>().Should().Be(1);
        body["data"]!["items"]![0]!["memberName"]!.GetValue<string>().Should().Contain(marker);
    }

    [Fact]
    public async Task GetFine_WithUnknownId_ShouldReturnBusinessCode()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var response = await client.GetAsync($"/api/fines/{Guid.NewGuid()}", ct);
        var body = await ApiTestClient.ReadJsonAsync(response, ct);

        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Fine.NotFound);
    }

    private static async Task<Guid> CreateFineAsync(HttpClient client, Guid memberId, decimal amount, CancellationToken ct)
    {
        var response = await client.PostAsJsonAsync(
            "/api/fines",
            new
            {
                MemberId = memberId,
                BorrowingRecordId = (Guid?)null,
                Amount = amount,
                Reason = "Overdue"
            },
            ct);

        var body = await ApiTestClient.ReadJsonAsync(response, ct);
        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Common.Success);
        return body["data"]!["id"]!.GetValue<Guid>();
    }
}
