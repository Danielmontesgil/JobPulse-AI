using JobPulse.Api.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<JobPulseDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new
{
    status = "ok",
    service = "JobPulse.Api",
    utcNow = DateTime.UtcNow
}));

app.MapGet("/api/info", () => Results.Ok(new
{
    name = "JobPulse-AI",
    version = "0.1.0",
    environment = app.Environment.EnvironmentName
}));

app.Run();
