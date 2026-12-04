using PrologInventory.HttpClientRepo.Extensions;
using PrologInventory.Api.Middleware;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services
    .AddOpenApi()
    .AddPrologInventory(builder.Configuration);

var app = builder.Build();

// Configure the HTTP request pipeline.
app.UseMiddleware<GlobalExceptionHandlerMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection()

.UseAuthorization();

app.MapControllers();

app.MapGet("/", () => $"Welcome to Prolog Inventory API v1.0");

app.Run();
