using D_Mendez_Empanadas.Data.Context;
using D_Mendez_Empanadas.Data.Interfaces;
using D_Mendez_Empanadas.Data.Repositories;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

builder.Services.AddDbContext<DMendezEmpanadasContext>(options =>
{
    options.UseInMemoryDatabase("MendezEmpanadasDB");
});

var app = builder.Build();

builder.Services.AddScoped<ITestEntity, TestEntityRepository>();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();
