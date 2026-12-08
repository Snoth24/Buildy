using Microsoft.Extensions.Hosting;

var builder = DistributedApplication.CreateBuilder(args);

// ============================================
// INFRASTRUCTURE RESOURCES
// ============================================

var sqlPassword = builder.AddParameter("sql-password", secret: true);
var sqlServer = builder.AddSqlServer("sqlserver", password: sqlPassword, port: 1433)
    .WithDataVolume("buildy-sqlserver-data")
    .WithLifetime(ContainerLifetime.Persistent);

var dbName = builder.Configuration["Database:Name"] ?? "Buildy_Development";
var buildyDb = sqlServer.AddDatabase("buildydb", dbName);

var redis = builder.AddRedis("redis", port: 6379)
    .WithDataVolume("buildy-redis-data")
    .WithRedisCommander(c => c.WithHostPort(8081))
    .WithLifetime(ContainerLifetime.Persistent);

var storage = builder.AddAzureStorage("storage")
    .RunAsEmulator();
var blobs = storage.AddBlobs("blobs");

var siteCertificatePath = builder.Configuration["LocalSiteCertificate:Path"];
var siteCertificateKeyPath = builder.Configuration["LocalSiteCertificate:KeyPath"];
if (string.IsNullOrWhiteSpace(siteCertificatePath) != string.IsNullOrWhiteSpace(siteCertificateKeyPath))
{
    throw new InvalidOperationException(
        "Configure both LocalSiteCertificate:Path and LocalSiteCertificate:KeyPath, or leave both unset.");
}

var api = builder.AddProject<Projects.Buildy_Api>("api")
    .WithReference(buildyDb)
    .WithReference(redis)
    .WithReference(blobs)
    .WaitFor(buildyDb)
    .WaitFor(redis)
    .WaitFor(blobs)
    .WithHttpHealthCheck("/health")
    .WithEnvironment("Sites__BaseDomain", builder.Configuration["Sites:BaseDomain"] ?? "buildy.localhost")
    .WithEnvironment("ASPIRE_DASHBOARD_OTLP_ENDPOINT", builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]);

if (!string.IsNullOrWhiteSpace(siteCertificatePath) && !string.IsNullOrWhiteSpace(siteCertificateKeyPath))
{
    api.WithEnvironment("Kestrel__Certificates__Default__Path", siteCertificatePath)
        .WithEnvironment("Kestrel__Certificates__Default__KeyPath", siteCertificateKeyPath);
}

var frontendPath = Path.GetFullPath(Path.Combine(
    AppContext.BaseDirectory,
    "..", "..", "..", "..", "..", "..",
    "src", "frontend", "buildy-portal"));

if (!Directory.Exists(frontendPath))
{
    throw new DirectoryNotFoundException($"Angular application directory was not found: {frontendPath}");
}

// "start:local" serves the portal against the real API: the dev server proxies /api to
// BUILDY_API_URL (https, because the API redirects http to https). "start" keeps the mocks.
var frontend = builder.AddJavaScriptApp("frontend", frontendPath, "start:local")
    .WithHttpEndpoint(port: 4200, env: "PORT")
    .WithExternalHttpEndpoints()
    .WithEnvironment("NG_APP_API_URL", api.GetEndpoint("http"))
    .WithEnvironment("BUILDY_API_URL", api.GetEndpoint("https"))
    .WithEnvironment("NG_APP_ENVIRONMENT", builder.Environment.EnvironmentName)
    .WithEnvironment("ASPIRE_DASHBOARD_OTLP_ENDPOINT", builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"])
    .WaitFor(api);

if (builder.Environment.IsDevelopment())
{
    frontend.WithEnvironment("BROWSER", "none");
}

builder.Build().Run();
