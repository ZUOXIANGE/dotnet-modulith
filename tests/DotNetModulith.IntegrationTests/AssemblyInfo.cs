using Xunit;
using Xunit.v3;

// 集成测试共享 PostgreSQL / RabbitMQ / S3 容器与同一个 WebApplicationFactory，
// 并行执行会争用容器资源并造成数据互相污染，因此整程序集关闭并行。
[assembly: Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]
