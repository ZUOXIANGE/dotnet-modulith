using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DotNetModulith.Abstractions.Results;
using DotNetModulith.IntegrationTests.Fixtures;
using FluentAssertions;

namespace DotNetModulith.IntegrationTests;

/// <summary>
/// 集成测试共享的 HTTP 辅助方法，统一登录与资源准备流程
/// </summary>
internal static class ApiTestClient
{
    public const string AdminUserName = "admin";
    public const string AdminPassword = "Admin@123456";

    /// <summary>
    /// 以管理员身份登录并返回带 Bearer 令牌的 HttpClient
    /// </summary>
    public static async Task<HttpClient> CreateAdminClientAsync(
        ApiWebApplicationFactory factory,
        CancellationToken ct)
    {
        await factory.InitializeUsersModuleAsync();

        var client = factory.CreateClient();
        var token = await LoginAsync(client, AdminUserName, AdminPassword, ct);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public static async Task<string> LoginAsync(
        HttpClient client,
        string userName,
        string password,
        CancellationToken ct)
    {
        var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new
            {
                UserName = userName,
                Password = password,
                CaptchaId = "test",
                CaptchaCode = "test"
            },
            ct);

        response.IsSuccessStatusCode.Should().BeTrue();
        var body = await ReadJsonAsync(response, ct);
        body["code"]!.GetValue<int>().Should().Be(ApiCodes.Common.Success);

        return body["data"]!["accessToken"]!.GetValue<string>();
    }

    public static async Task<JsonObject> ReadJsonAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonObject>(ct);
        body.Should().NotBeNull();
        return body!;
    }

    public static int CodeOf(JsonObject body) => body["code"]!.GetValue<int>();

    public static async Task<Guid> CreateCategoryAsync(HttpClient client, string name, CancellationToken ct)
    {
        var response = await client.PostAsJsonAsync(
            "/api/categories",
            new
            {
                Name = $"{name}-{Guid.NewGuid():N}",
                Description = "集成测试分类",
                ParentId = (Guid?)null,
                SortOrder = 1
            },
            ct);

        var body = await ReadJsonAsync(response, ct);
        CodeOf(body).Should().Be(ApiCodes.Common.Success);
        return body["data"]!["id"]!.GetValue<Guid>();
    }

    public static async Task<Guid> CreateBookAsync(
        HttpClient client,
        Guid categoryId,
        string title,
        int totalCopies,
        CancellationToken ct)
    {
        var response = await client.PostAsJsonAsync(
            "/api/books",
            new
            {
                Isbn = Guid.NewGuid().ToString("N")[..13],
                Title = title,
                Author = "集成测试作者",
                Publisher = "集成测试出版社",
                PublishDate = new DateOnly(2024, 1, 1),
                Description = "集成测试图书",
                CategoryId = categoryId,
                TotalCopies = totalCopies
            },
            ct);

        var body = await ReadJsonAsync(response, ct);
        CodeOf(body).Should().Be(ApiCodes.Common.Success);
        return body["data"]!["id"]!.GetValue<Guid>();
    }

    public static async Task<Guid> CreateMemberAsync(
        HttpClient client,
        string name,
        CancellationToken ct)
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var response = await client.PostAsJsonAsync(
            "/api/members",
            new
            {
                Name = name,
                Phone = $"13{suffix[..9]}",
                Email = $"member-{suffix}@modulith.local",
                Address = "集成测试地址",
                MembershipType = "Student",
                JoinDate = DateOnly.FromDateTime(DateTime.UtcNow)
            },
            ct);

        var body = await ReadJsonAsync(response, ct);
        CodeOf(body).Should().Be(ApiCodes.Common.Success);
        return body["data"]!["id"]!.GetValue<Guid>();
    }
}
