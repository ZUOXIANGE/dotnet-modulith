using System.Net.Http.Json;
using DotNetModulith.Abstractions.Results;
using DotNetModulith.IntegrationTests.Fixtures;
using FluentAssertions;
using Xunit;

namespace DotNetModulith.IntegrationTests;

[Collection("Api collection")]
public sealed class BorrowingApiTests : IClassFixture<ApiWebApplicationFactory>
{
    private readonly ApiWebApplicationFactory _factory;

    public BorrowingApiTests(ApiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task BorrowBook_ShouldDecreaseAvailableCopiesAndIncreaseMemberBorrowCount()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var categoryId = await ApiTestClient.CreateCategoryAsync(client, "借阅分类", ct);
        var bookId = await ApiTestClient.CreateBookAsync(client, categoryId, "借阅测试图书", 2, ct);
        var memberId = await ApiTestClient.CreateMemberAsync(client, "借阅测试会员", ct);

        var response = await client.PostAsJsonAsync(
            "/api/borrowings/borrow",
            new { BookId = bookId, MemberId = memberId, BorrowDays = 30 },
            ct);

        var body = await ApiTestClient.ReadJsonAsync(response, ct);
        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Common.Success);
        body["data"]!["status"]!.GetValue<string>().Should().Be("Borrowed");
        body["data"]!["bookTitle"]!.GetValue<string>().Should().Be("借阅测试图书");
        body["data"]!["memberName"]!.GetValue<string>().Should().Be("借阅测试会员");

        var book = await ApiTestClient.ReadJsonAsync(await client.GetAsync($"/api/books/{bookId}", ct), ct);
        book["data"]!["availableCopies"]!.GetValue<int>().Should().Be(1);

        var member = await ApiTestClient.ReadJsonAsync(await client.GetAsync($"/api/members/{memberId}", ct), ct);
        member["data"]!["currentBorrowCount"]!.GetValue<int>().Should().Be(1);
    }

    [Fact]
    public async Task BorrowSameBookTwice_ShouldReturnBusinessCode()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var categoryId = await ApiTestClient.CreateCategoryAsync(client, "重复借阅分类", ct);
        var bookId = await ApiTestClient.CreateBookAsync(client, categoryId, "重复借阅图书", 2, ct);
        var memberId = await ApiTestClient.CreateMemberAsync(client, "重复借阅会员", ct);

        var first = await client.PostAsJsonAsync(
            "/api/borrowings/borrow",
            new { BookId = bookId, MemberId = memberId, BorrowDays = 30 },
            ct);
        ApiTestClient.CodeOf(await ApiTestClient.ReadJsonAsync(first, ct)).Should().Be(ApiCodes.Common.Success);

        var second = await client.PostAsJsonAsync(
            "/api/borrowings/borrow",
            new { BookId = bookId, MemberId = memberId, BorrowDays = 30 },
            ct);
        var body = await ApiTestClient.ReadJsonAsync(second, ct);

        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Borrowing.AlreadyBorrowedSameBook);
    }

    [Fact]
    public async Task BorrowBook_WithUnknownBook_ShouldReturnBookNotFoundCode()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var memberId = await ApiTestClient.CreateMemberAsync(client, "无书会员", ct);

        var response = await client.PostAsJsonAsync(
            "/api/borrowings/borrow",
            new { BookId = Guid.NewGuid(), MemberId = memberId, BorrowDays = 30 },
            ct);
        var body = await ApiTestClient.ReadJsonAsync(response, ct);

        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Book.NotFound);
    }

    [Fact]
    public async Task ReturnBook_ShouldRestoreCopiesAndDecrementBorrowCount()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var categoryId = await ApiTestClient.CreateCategoryAsync(client, "归还分类", ct);
        var bookId = await ApiTestClient.CreateBookAsync(client, categoryId, "归还测试图书", 1, ct);
        var memberId = await ApiTestClient.CreateMemberAsync(client, "归还测试会员", ct);

        var borrow = await ApiTestClient.ReadJsonAsync(
            await client.PostAsJsonAsync(
                "/api/borrowings/borrow",
                new { BookId = bookId, MemberId = memberId, BorrowDays = 30 },
                ct),
            ct);
        var borrowingId = borrow["data"]!["id"]!.GetValue<Guid>();

        var returnResponse = await client.PostAsJsonAsync(
            $"/api/borrowings/{borrowingId}/return",
            new { Notes = "集成测试归还" },
            ct);
        var returnBody = await ApiTestClient.ReadJsonAsync(returnResponse, ct);

        ApiTestClient.CodeOf(returnBody).Should().Be(ApiCodes.Common.Success);
        returnBody["data"]!["status"]!.GetValue<string>().Should().Be("Returned");
        returnBody["data"]!["notes"]!.GetValue<string>().Should().Be("集成测试归还");

        var book = await ApiTestClient.ReadJsonAsync(await client.GetAsync($"/api/books/{bookId}", ct), ct);
        book["data"]!["availableCopies"]!.GetValue<int>().Should().Be(1);

        var member = await ApiTestClient.ReadJsonAsync(await client.GetAsync($"/api/members/{memberId}", ct), ct);
        member["data"]!["currentBorrowCount"]!.GetValue<int>().Should().Be(0);
    }

    [Fact]
    public async Task ReturnBook_Twice_ShouldReturnBusinessCode()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var categoryId = await ApiTestClient.CreateCategoryAsync(client, "重复归还分类", ct);
        var bookId = await ApiTestClient.CreateBookAsync(client, categoryId, "重复归还图书", 1, ct);
        var memberId = await ApiTestClient.CreateMemberAsync(client, "重复归还会员", ct);

        var borrow = await ApiTestClient.ReadJsonAsync(
            await client.PostAsJsonAsync(
                "/api/borrowings/borrow",
                new { BookId = bookId, MemberId = memberId, BorrowDays = 30 },
                ct),
            ct);
        var borrowingId = borrow["data"]!["id"]!.GetValue<Guid>();

        await client.PostAsJsonAsync($"/api/borrowings/{borrowingId}/return", new { Notes = (string?)null }, ct);

        var second = await client.PostAsJsonAsync($"/api/borrowings/{borrowingId}/return", new { Notes = (string?)null }, ct);
        var body = await ApiTestClient.ReadJsonAsync(second, ct);

        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Borrowing.InvalidStatusForReturn);
    }

    [Fact]
    public async Task RenewBorrowing_BeyondConfiguredLimit_ShouldReturnBusinessCode()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var categoryId = await ApiTestClient.CreateCategoryAsync(client, "续借分类", ct);
        var bookId = await ApiTestClient.CreateBookAsync(client, categoryId, "续借测试图书", 1, ct);
        var memberId = await ApiTestClient.CreateMemberAsync(client, "续借测试会员", ct);

        var borrow = await ApiTestClient.ReadJsonAsync(
            await client.PostAsJsonAsync(
                "/api/borrowings/borrow",
                new { BookId = bookId, MemberId = memberId, BorrowDays = 30 },
                ct),
            ct);
        var borrowingId = borrow["data"]!["id"]!.GetValue<Guid>();
        var originalDueDate = DateOnly.Parse(borrow["data"]!["dueDate"]!.GetValue<string>());

        // 默认配置允许续借 3 次
        for (var i = 0; i < 3; i++)
        {
            var renew = await client.PostAsync($"/api/borrowings/{borrowingId}/renew", null, ct);
            var renewBody = await ApiTestClient.ReadJsonAsync(renew, ct);
            ApiTestClient.CodeOf(renewBody).Should().Be(ApiCodes.Common.Success);
            renewBody["data"]!["renewalCount"]!.GetValue<int>().Should().Be(i + 1);
        }

        var details = await ApiTestClient.ReadJsonAsync(await client.GetAsync($"/api/borrowings/{borrowingId}", ct), ct);
        DateOnly.Parse(details["data"]!["dueDate"]!.GetValue<string>()).Should().Be(originalDueDate.AddDays(90));

        var fourth = await client.PostAsync($"/api/borrowings/{borrowingId}/renew", null, ct);
        var fourthBody = await ApiTestClient.ReadJsonAsync(fourth, ct);

        ApiTestClient.CodeOf(fourthBody).Should().Be(ApiCodes.Borrowing.MaxRenewalReached);
    }

    [Fact]
    public async Task GetBorrowings_WithKeyword_ShouldMatchBookTitleAndMemberName()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var categoryId = await ApiTestClient.CreateCategoryAsync(client, "关键字分类", ct);
        var marker = Guid.NewGuid().ToString("N")[..8];

        var matchedBookId = await ApiTestClient.CreateBookAsync(client, categoryId, $"关键字图书-{marker}", 2, ct);
        var otherBookId = await ApiTestClient.CreateBookAsync(client, categoryId, "无关图书", 2, ct);
        var memberId = await ApiTestClient.CreateMemberAsync(client, "关键字会员", ct);

        foreach (var bookId in new[] { matchedBookId, otherBookId })
        {
            await client.PostAsJsonAsync(
                "/api/borrowings/borrow",
                new { BookId = bookId, MemberId = memberId, BorrowDays = 30 },
                ct);
        }

        var response = await client.GetAsync($"/api/borrowings?keyword={Uri.EscapeDataString(marker)}", ct);
        var body = await ApiTestClient.ReadJsonAsync(response, ct);

        ApiTestClient.CodeOf(body).Should().Be(ApiCodes.Common.Success);
        body["data"]!["total"]!.GetValue<int>().Should().Be(1);

        var items = body["data"]!["items"]!.AsArray();
        items.Should().HaveCount(1);
        items[0]!["bookTitle"]!.GetValue<string>().Should().Contain(marker);
    }

    [Fact]
    public async Task GetBorrowings_WithStatusFilter_ShouldOnlyReturnMatchingStatus()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await ApiTestClient.CreateAdminClientAsync(_factory, ct);

        var categoryId = await ApiTestClient.CreateCategoryAsync(client, "状态过滤分类", ct);
        var bookId = await ApiTestClient.CreateBookAsync(client, categoryId, "状态过滤图书", 2, ct);
        var memberId = await ApiTestClient.CreateMemberAsync(client, "状态过滤会员", ct);

        var borrow = await ApiTestClient.ReadJsonAsync(
            await client.PostAsJsonAsync(
                "/api/borrowings/borrow",
                new { BookId = bookId, MemberId = memberId, BorrowDays = 30 },
                ct),
            ct);
        var borrowingId = borrow["data"]!["id"]!.GetValue<Guid>();

        var borrowed = await ApiTestClient.ReadJsonAsync(await client.GetAsync("/api/borrowings?status=Borrowed", ct), ct);
        borrowed["data"]!["total"]!.GetValue<int>().Should().Be(1);

        await client.PostAsJsonAsync($"/api/borrowings/{borrowingId}/return", new { Notes = (string?)null }, ct);

        var afterReturn = await ApiTestClient.ReadJsonAsync(await client.GetAsync("/api/borrowings?status=Borrowed", ct), ct);
        afterReturn["data"]!["total"]!.GetValue<int>().Should().Be(0);

        var returned = await ApiTestClient.ReadJsonAsync(await client.GetAsync("/api/borrowings?status=Returned", ct), ct);
        returned["data"]!["total"]!.GetValue<int>().Should().Be(1);
    }
}
