using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Seqodometer;
using Seqodometer.Sample.Mvc.Data;
using Seqodometer.Sample.Mvc.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

var dbPath = Path.Combine(builder.Environment.ContentRootPath, "App_Data", "seqodometer-sample.db");
builder.Services.AddDbContext<SampleAppDbContext>(opt =>
    opt.UseSqlite($"Data Source={dbPath};Pooling=True;Default Timeout=10"));

builder.Services.AddHttpContextAccessor();

builder.Services.AddSeqodometer(o => o
    .DefineSequence("member", "M-{yyyy}-{seq:4}")
    .AddCodeSet<SampleOrderType>("order-type", "單據類型", t => t switch
    {
        SampleOrderType.Sale => "S",
        SampleOrderType.Return => "R",
        SampleOrderType.Repair => "W",
        _ => "X",
    })
    .AddContextValue<PlantValueSource>("plant", "廠別")
    .AddContextValue<MachineValueSource>("machine", "機器代號")
    .AddContextValue<EnvironmentValueSource>("env-code", "執行環境")
    .UseClock<DemoClock>(ServiceLifetime.Singleton)
    .UseDefinitionCache(TimeSpan.FromMinutes(2)))
    .AddSeqodometerEntityFrameworkCore<SampleAppDbContext>();

builder.Services.AddControllersWithViews()
    .AddJsonOptions(opt =>
    {
        opt.JsonSerializerOptions.PropertyNameCaseInsensitive = true;
        opt.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        opt.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
    });

var app = builder.Build();

await SampleDataSeeder.InitializeAsync(app.Services);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
}

app.UseStaticFiles();
app.UseRouting();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Dispensers}/{action=Index}/{id?}");

app.Run();

internal enum SampleOrderType
{
    Sale,
    Return,
    Repair,
}
