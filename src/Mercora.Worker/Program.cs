using Mercora.Application;
using Mercora.Infrastructure;
using Mercora.Worker;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHostedService<ListingIngestionWorker>();

var host = builder.Build();
host.Run();
