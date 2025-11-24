using TreeCrowns.Models;
using TreeCrowns.Services;

var builder = WebApplication.CreateBuilder(args);

// 1) MVC & other framework services
builder.Services.AddControllersWithViews();
builder.Services.AddMemoryCache();

// 2) YOUR app services (register before Build)
builder.Services.AddSingleton<ProcessingQueue>();
builder.Services.AddSingleton<ProcessingRunner>();

// 3) BlobFactory service
builder.Services.AddSingleton<BlobFactory>();

// ?? NEW: Allow turning the background worker off via config (e.g., in Production)
var disableWorker = builder.Configuration.GetValue<bool>("DisableWorker");
if (!disableWorker)
{
    builder.Services.AddHostedService<ProcessingWorker>();
}

// Bind strongly-typed options
builder.Services.Configure<ProcessingOptions>(builder.Configuration.GetSection("Processing"));

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthorization();

// Default route — keep as-is (your /Processing page still works via nav)
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();