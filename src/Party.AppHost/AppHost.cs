var builder = DistributedApplication.CreateBuilder(args);

builder.AddDotnetProject("web", "../Party.Web/Party.Web.csproj")
    .WithExternalHttpEndpoints();

builder.Build().Run();
