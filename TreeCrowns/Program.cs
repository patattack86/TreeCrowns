using TreeCrowns.Models;
using TreeCrowns.Services;


var builder = WebApplication.CreateBuilder(args);

// 1) MVC & other framework services
builder.Services.AddControllersWithViews();
builder.Services.AddMemoryCache();

// 2) YOUR app services (register before Build)
builder.Services.AddSingleton<ProcessingQueue>();
builder.Services.AddSingleton<ProcessingRunner>();
builder.Services.AddHostedService<ProcessingWorker>();

// Add services to the container.
//builder.Services.AddControllersWithViews();
builder.Services.Configure<ProcessingOptions>(builder.Configuration.GetSection("Processing"));

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
