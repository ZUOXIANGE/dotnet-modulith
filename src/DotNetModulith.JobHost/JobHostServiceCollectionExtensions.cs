using DotNetCore.CAP;
using DotNetModulith.JobHost.Infrastructure;
using DotNetModulith.Modules.Borrowing.Application.Jobs;
using DotNetModulith.Modules.Reservation.Application.Jobs;
using DotNetModulith.ServiceDefaults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TickerQ.Dashboard.DependencyInjection;
using TickerQ.DependencyInjection;
using TickerQ.EntityFrameworkCore.DependencyInjection;

namespace DotNetModulith.JobHost;

public static class JobHostServiceCollectionExtensions
{
    public static IServiceCollection AddJobHostServices(this IServiceCollection services, IConfiguration configuration)
    {
        services
            .AddOptions<CapMessagingOptions>()
            .Bind(configuration.GetSection(CapMessagingOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services
            .AddOptions<RabbitMqOptions>()
            .Bind(configuration.GetSection(RabbitMqOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddTickerQ(options =>
        {
            var tickerQConnection = configuration.GetConnectionString("tickerqdb")
                ?? throw new InvalidOperationException("TickerQ database connection string not found.");

            options.AddOperationalStore(ef =>
            {
                ef.SetSchema("ticker");
                ef.UseTickerQDbContext<TickerQSchedulerDbContext>(
                    db => db.UseNpgsql(
                        tickerQConnection,
                        npgsql => npgsql.MigrationsAssembly(typeof(TickerQSchedulerDbContext).Assembly.FullName)),
                    schema: "ticker");
            });

            options.AddDashboard(dashboard =>
            {
                dashboard.SetBasePath("/tickerq-dashboard");
                dashboard.SetGroupName("tickerq");
            });

            // TickerQ 11 起 cron 表达式不再写在 [TickerFunction] 上，统一在此声明并由 TickerQ 做指纹对账。
            // 表达式优先取配置，缺省时回落到模块内置默认值，避免缺少配置项导致启动失败。
            options.SeedCronTickers((crons, serviceProvider) =>
            {
                var config = serviceProvider.GetRequiredService<IConfiguration>();

                crons.Add(
                    OverdueDetectionJob.FunctionName,
                    config["Scheduling:OverdueDetectionCron"] ?? OverdueDetectionJob.DefaultCronExpression);

                crons.Add(
                    ReservationExpiryJob.FunctionName,
                    config["Scheduling:ReservationExpiryCron"] ?? ReservationExpiryJob.DefaultCronExpression);
            });
        });

        var capSettings = configuration
            .GetSection(CapMessagingOptions.SectionName)
            .Get<CapMessagingOptions>() ?? new CapMessagingOptions();

        var rabbitMqOptions = configuration
            .GetSection(RabbitMqOptions.SectionName)
            .Get<RabbitMqOptions>() ?? new RabbitMqOptions();

        services.AddCap(cap =>
        {
            cap.DefaultGroupName = capSettings.DefaultGroupName;
            cap.Version = capSettings.Version;
            cap.FailedRetryCount = capSettings.FailedRetryCount;
            cap.FailedRetryInterval = capSettings.FailedRetryInterval;

            var capDbConnection = configuration.GetConnectionString("modulithdb")
                ?? throw new InvalidOperationException("CAP database connection string not found.");

            cap.UsePostgreSql(capDbConnection);

            cap.UseRabbitMQ(rabbitMq =>
            {
                rabbitMq.HostName = rabbitMqOptions.HostName;
                rabbitMq.Port = rabbitMqOptions.Port;
                rabbitMq.UserName = rabbitMqOptions.UserName;
                rabbitMq.Password = rabbitMqOptions.Password;
                rabbitMq.VirtualHost = rabbitMqOptions.VirtualHost;
            });
        });

        services.AddHealthChecks()
            .AddNpgSql(
                configuration.GetConnectionString("modulithdb")!,
                name: "postgresql",
                tags: ["ready"])
            .AddNpgSql(
                configuration.GetConnectionString("tickerqdb")!,
                name: "tickerq-postgresql",
                tags: ["ready"]);

        return services;
    }
}
