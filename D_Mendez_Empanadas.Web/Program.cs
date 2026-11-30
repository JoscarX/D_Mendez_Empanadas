using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using D_Mendez_Empanadas.Data.Context;
using D_Mendez_Empanadas.Data.Entities;
using D_Mendez_Empanadas.Data.Interfaces;
using D_Mendez_Empanadas.Data.Repositories;
using D_Mendez_Empanadas.Web.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

if (args is ["--hash-administrator"])
{
    Console.Error.Write("Contraseña administrativa (mínimo 12 caracteres): ");
    var characters = new List<char>();
    while (Console.ReadKey(intercept: true) is var key && key.Key != ConsoleKey.Enter)
    {
        if (key.Key == ConsoleKey.Backspace && characters.Count > 0)
            characters.RemoveAt(characters.Count - 1);
        else if (!char.IsControl(key.KeyChar))
            characters.Add(key.KeyChar);
    }
    Console.Error.WriteLine();
    if (characters.Count is < 12 or > 256)
    {
        Console.Error.WriteLine("La contraseña debe tener entre 12 y 256 caracteres.");
        Environment.ExitCode = 1;
        return;
    }

    Console.WriteLine(new PasswordHasher<string>().HashPassword("administrator", new string(characters.ToArray())));
    return;
}

var builder = WebApplication.CreateBuilder(args);
var development = builder.Environment.IsDevelopment();
var test = builder.Environment.IsEnvironment("Test");

builder.Services.AddControllers().AddJsonOptions(options =>
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddSingleton(services =>
{
    var configuration = services.GetRequiredService<IConfiguration>();
    var settings = configuration.GetSection("Sales").Get<SalesSettings>() ?? new SalesSettings();
    settings.Storage ??= test ? "InMemory" : "Sqlite";
    if (test)
        settings.DatabaseName ??= Guid.NewGuid().ToString();
    settings.Validate(!development && !test, configuration.GetConnectionString("Sales"));
    return settings;
});
builder.Services.AddDbContext<DMendezEmpanadasContext>((services, options) =>
{
    var settings = services.GetRequiredService<SalesSettings>();
    var configuration = services.GetRequiredService<IConfiguration>();
    if (settings.Storage == "InMemory")
        options.UseInMemoryDatabase(settings.DatabaseName ?? "MendezEmpanadasDB");
    else
        options.UseSqlite(configuration.GetConnectionString("Sales")!);
});
builder.Services.AddScoped<ITestEntity, TestEntityRepository>();
builder.Services.AddScoped<ISalesRepository, SalesRepository>();
builder.Services.AddScoped<PromotionService>();
builder.Services.AddScoped<PricingService>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddSingleton<SalesWriteGate>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IPaymentProvider>(services =>
    (development || test) && services.GetRequiredService<SalesSettings>().TestPayments
        ? new DevelopmentPaymentProvider()
        : new UnavailablePaymentProvider());
builder.Services.AddAuthentication("SalesSession")
    .AddPolicyScheme("SalesSession", null, options =>
    {
        options.ForwardDefaultSelector = context =>
        {
            var path = context.Request.Path;
            return path.StartsWithSegments("/api/admin") || path == "/api/session/administrator" ||
                path == "/api/session/logout" || (path == "/api/session" && context.Request.Query["scope"] == "admin")
                ? "AdministratorSession" : "CustomerSession";
        };
    })
    .AddCookie("CustomerSession", options =>
    {
        options.Cookie.Name = "Mendez.Customer";
        options.ExpireTimeSpan = TimeSpan.FromDays(30);
        ConfigureSessionCookie(options);
    })
    .AddCookie("AdministratorSession", options =>
    {
        options.Cookie.Name = "Mendez.Administrator";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        ConfigureSessionCookie(options);
    });

void ConfigureSessionCookie(CookieAuthenticationOptions options)
{
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = development || test ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    options.SlidingExpiration = false;
}
builder.Services.AddAuthorization();
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.SecurePolicy = development || test ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;
    options.AddPolicy("admin-login", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 8, Window = TimeSpan.FromMinutes(2) }));
});

var app = builder.Build();
var sales = app.Services.GetRequiredService<SalesSettings>();
await using (var scope = app.Services.CreateAsyncScope())
{
    var database = scope.ServiceProvider.GetRequiredService<DMendezEmpanadasContext>();
    await database.Database.EnsureCreatedAsync();
    if (development && sales.DemoCatalog && !await database.Products.AnyAsync() && !await database.Categories.AnyAsync())
    {
        database.Categories.AddRange(new Category { Id = 1, Name = "Clásicas" },
            new Category { Id = 2, Name = "Vegetarianas" });
        database.Products.AddRange(
            new Product { Id = 1, CategoryId = 1, Name = "Pino", Description = "Carne, cebolla y aceituna.", Price = 125 },
            new Product { Id = 2, CategoryId = 1, Name = "Pollo", Description = "Pollo sazonado y cebolla.", Price = 120 },
            new Product { Id = 3, CategoryId = 2, Name = "Queso", Description = "Queso fundido en masa dorada.", Price = 110 },
            new Product { Id = 4, CategoryId = 2, Name = "Espinaca y queso", Description = "Espinaca y queso cremoso.", Price = 130 });
        await database.SaveChangesAsync();
    }
}

app.UseExceptionHandler();
if (development)
    app.MapOpenApi();

if (!development && !test || app.Urls.Any(url => url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) ||
    (app.Configuration["urls"]?.Contains("https://", StringComparison.OrdinalIgnoreCase) ?? false))
    app.UseHttpsRedirection();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.Use(async (context, next) =>
{
    var path = context.Request.Path;
    var salesApi = path.StartsWithSegments("/api") && !path.StartsWithSegments("/api/TestEntity");
    if (salesApi)
        context.Response.Headers.CacheControl = "no-store";

    try
    {
        if (salesApi && (HttpMethods.IsPost(context.Request.Method) || HttpMethods.IsPut(context.Request.Method) ||
            HttpMethods.IsPatch(context.Request.Method) || HttpMethods.IsDelete(context.Request.Method)))
        {
            var antiforgery = context.RequestServices.GetRequiredService<IAntiforgery>();
            await antiforgery.ValidateRequestAsync(context);
        }
        await next(context);
    }
    catch (AntiforgeryValidationException)
    {
        await Results.BadRequest(new ProblemDetails { Status = 400, Detail = "La sesión cambió. Recarga la página." })
            .ExecuteAsync(context);
    }
    catch (SalesException error)
    {
        await Results.Json(new { Detail = error.Message, error.Quote }, statusCode: error.Status).ExecuteAsync(context);
    }
});

app.MapControllers();
app.Run();

public partial class Program;
