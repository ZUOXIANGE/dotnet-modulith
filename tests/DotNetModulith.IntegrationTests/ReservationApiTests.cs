using System.Net.Http.Json;
using DotNetModulith.Abstractions.Results;
using DotNetModulith.IntegrationTests.Fixtures;
using FluentAssertions;
using Xunit;

namespace DotNetModulith.IntegrationTests;

[Collection("Api collection")]
public sealed class ReservationApiTests : IClassFixture<ApiWebApplicationFactory>
{
    private readonly ApiWebApplicationFactory _factory;

    public ReservationApiTests(ApiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task CreateReservation_ShouldAssignIncrementingQueuePosition()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var categoryId = await ApiTestClient.CreateCategoryAsync(client, "预约分类", ct);
        var bookId = await ApiTestClient.CreateBookAsync(client, categoryId, "预约测试图书", 1, ct);

        var firstMemberId = await ApiTestClient.CreateMemberAsync(client, "预约会员甲", ct);
        var secondMemberId = await ApiTestClient.CreateMemberAsync(client, "预约会员乙", ct);

        var first = await ApiTestClient.ReadJsonAsync(
            await client.PostAsJsonAsync("/api/reservations", new { BookId = bookId, MemberId = firstMemberId }, ct),
            ct);
        ApiTestClient.CodeOf(first).Should().Be(ApiCodes.Common.Success);
        first["data"]!["status"]!.GetValue<string>().Should().Be("Pending");
        first["data"]!["queuePosition"]!.GetValue<int>().Should().Be(1);

        var second = await ApiTestClient.ReadJsonAsync(
            await client.PostAsJsonAsync("/api/reservations", new { BookId = bookId, MemberId = secondMemberId }, ct),
            ct);
        second["data"]!["queuePosition"]!.GetValue<int>().Should().Be(2);
    }

    [Fact]
    public async Task CreateReservation_TwiceForSameMemberAndBook_ShouldReturnBusinessCode()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var categoryId = await ApiTestClient.CreateCategoryAsync(client, "重复预约分类", ct);
        var bookId = await ApiTestClient.CreateBookAsync(client, categoryId, "重复预约图书", 1, ct);
        var memberId = await ApiTestClient.CreateMemberAsync(client, "重复预约会员", ct);

        await client.PostAsJsonAsync("/api/reservations", new { BookId = bookId, MemberId = memberId }, ct);

        var second = await client.PostAsJsonAsync("/api/reservations", new { BookId = bookId, MemberId = memberId }, ct);
        var body = await ApiTestClient.ReadJsonAsync(second, ct);

        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Reservation.DuplicatePendingReservation);
    }

    [Fact]
    public async Task FulfillNextReservation_ShouldFulfillHeadOfQueue()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var categoryId = await ApiTestClient.CreateCategoryAsync(client, "满足预约分类", ct);
        var bookId = await ApiTestClient.CreateBookAsync(client, categoryId, "满足预约图书", 1, ct);

        var firstMemberId = await ApiTestClient.CreateMemberAsync(client, "排队会员甲", ct);
        var secondMemberId = await ApiTestClient.CreateMemberAsync(client, "排队会员乙", ct);

        await client.PostAsJsonAsync("/api/reservations", new { BookId = bookId, MemberId = firstMemberId }, ct);
        await client.PostAsJsonAsync("/api/reservations", new { BookId = bookId, MemberId = secondMemberId }, ct);

        var fulfill = await ApiTestClient.ReadJsonAsync(
            await client.PostAsJsonAsync("/api/reservations/fulfill-next", new { BookId = bookId }, ct),
            ct);

        ApiTestClient.CodeOf(fulfill).Should().Be(ApiCodes.Common.Success);
        fulfill["data"]!["status"]!.GetValue<string>().Should().Be("Fulfilled");
        fulfill["data"]!["memberId"]!.GetValue<Guid>().Should().Be(firstMemberId);

        var pending = await ApiTestClient.ReadJsonAsync(
            await client.GetAsync($"/api/reservations/by-book/{bookId}", ct),
            ct);
        pending["data"]!.AsArray().Should().HaveCount(1);
        pending["data"]![0]!["memberId"]!.GetValue<Guid>().Should().Be(secondMemberId);
    }

    [Fact]
    public async Task FulfillNextReservation_WithoutPending_ShouldReturnBusinessCode()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var categoryId = await ApiTestClient.CreateCategoryAsync(client, "无预约分类", ct);
        var bookId = await ApiTestClient.CreateBookAsync(client, categoryId, "无预约图书", 1, ct);

        var response = await client.PostAsJsonAsync("/api/reservations/fulfill-next", new { BookId = bookId }, ct);
        var body = await ApiTestClient.ReadJsonAsync(response, ct);

        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Reservation.NoPendingReservation);
    }

    [Fact]
    public async Task CancelReservation_ShouldRemoveFromPendingQueue()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var categoryId = await ApiTestClient.CreateCategoryAsync(client, "取消预约分类", ct);
        var bookId = await ApiTestClient.CreateBookAsync(client, categoryId, "取消预约图书", 1, ct);
        var memberId = await ApiTestClient.CreateMemberAsync(client, "取消预约会员", ct);

        var created = await ApiTestClient.ReadJsonAsync(
            await client.PostAsJsonAsync("/api/reservations", new { BookId = bookId, MemberId = memberId }, ct),
            ct);
        var reservationId = created["data"]!["id"]!.GetValue<Guid>();

        var cancel = await client.DeleteAsync($"/api/reservations/{reservationId}", ct);
        ApiTestClient.CodeOf(await ApiTestClient.ReadJsonAsync(cancel, ct)).Should().Be(ApiCodes.Common.Success);

        var pending = await ApiTestClient.ReadJsonAsync(
            await client.GetAsync($"/api/reservations/by-book/{bookId}", ct),
            ct);
        pending["data"]!.AsArray().Should().BeEmpty();

        var details = await ApiTestClient.ReadJsonAsync(
            await client.GetAsync($"/api/reservations/{reservationId}", ct),
            ct);
        details["data"]!["status"]!.GetValue<string>().Should().Be("Cancelled");
    }

    [Fact]
    public async Task CancelReservation_Twice_ShouldReturnBusinessCode()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var categoryId = await ApiTestClient.CreateCategoryAsync(client, "重复取消分类", ct);
        var bookId = await ApiTestClient.CreateBookAsync(client, categoryId, "重复取消图书", 1, ct);
        var memberId = await ApiTestClient.CreateMemberAsync(client, "重复取消会员", ct);

        var created = await ApiTestClient.ReadJsonAsync(
            await client.PostAsJsonAsync("/api/reservations", new { BookId = bookId, MemberId = memberId }, ct),
            ct);
        var reservationId = created["data"]!["id"]!.GetValue<Guid>();

        await client.DeleteAsync($"/api/reservations/{reservationId}", ct);

        var second = await client.DeleteAsync($"/api/reservations/{reservationId}", ct);
        var body = await ApiTestClient.ReadJsonAsync(second, ct);

        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Reservation.InvalidStatusForCancel);
    }

    [Fact]
    public async Task GetReservations_WithKeyword_ShouldMatchMemberName()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var categoryId = await ApiTestClient.CreateCategoryAsync(client, "预约关键字分类", ct);
        var bookId = await ApiTestClient.CreateBookAsync(client, categoryId, "预约关键字图书", 2, ct);

        var marker = Guid.NewGuid().ToString("N")[..8];
        var matchedMemberId = await ApiTestClient.CreateMemberAsync(client, $"关键字预约会员-{marker}", ct);
        var otherMemberId = await ApiTestClient.CreateMemberAsync(client, "无关预约会员", ct);

        await client.PostAsJsonAsync("/api/reservations", new { BookId = bookId, MemberId = matchedMemberId }, ct);
        await client.PostAsJsonAsync("/api/reservations", new { BookId = bookId, MemberId = otherMemberId }, ct);

        var response = await client.GetAsync($"/api/reservations?keyword={Uri.EscapeDataString(marker)}", ct);
        var body = await ApiTestClient.ReadJsonAsync(response, ct);

        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Common.Success);
        body["data"]!["total"]!.GetValue<int>().Should().Be(1);
        body["data"]!["items"]![0]!["memberName"]!.GetValue<string>().Should().Contain(marker);
    }
}
