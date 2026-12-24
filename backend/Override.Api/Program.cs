using Override.Api.Configuration;
using Override.Api.Endpoints;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOverrideCors(builder.Configuration, builder.Environment);

var app = builder.Build();

app.UseCors(CorsExtensions.DefaultPolicyName);

app.MapGet("/", () => Results.Ok(new
{
    name = "OVERRIDE API",
    tagline = "Surpass Your Limits.",
    health = "/api/health"
}));

app.MapHealthEndpoints();

app.Run();
