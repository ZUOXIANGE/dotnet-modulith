using System.ComponentModel.DataAnnotations;

namespace DotNetModulith.Modules.Storage;

public sealed class StorageOptions
{
    public const string SectionName = "Storage";

    [Required]
    public string Endpoint { get; set; } = "http://localhost:9000";

    [Required]
    public string AccessKey { get; set; } = "rustfsadmin";

    [Required]
    public string SecretKey { get; set; } = "rustfsadmin";

    [Required]
    public string BucketName { get; set; } = "modulith-files";

    public bool ForcePathStyle { get; set; } = true;

    public bool UseSsl { get; set; } = false;

    [Range(60, 86400)]
    public int PresignedUrlExpireSeconds { get; set; } = 900;

    /// <summary>
    /// 允许浏览器直传预签名地址的来源列表
    /// 对象存储默认不返回 CORS 头，浏览器直传 PUT 会因预检失败而被拦截，
    /// 因此需要在桶上显式配置 CORS 策略
    /// </summary>
    public string[] AllowedOrigins { get; set; } = ["*"];

    /// <summary>
    /// 是否在启动时自动配置桶 CORS 策略
    /// </summary>
    public bool ConfigureCors { get; set; } = true;
}
