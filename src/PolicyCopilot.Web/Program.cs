using PolicyCopilot.Web.Components;
using PolicyCopilot.Web.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddHttpClient<IPolicyCopilotApiClient, PolicyCopilotApiClient>(client =>
{
    var baseUrl = builder.Configuration["PolicyCopilotApi:BaseUrl"] ?? "http://localhost:5143";
    client.BaseAddress = new Uri(baseUrl);
    client.Timeout = TimeSpan.FromSeconds(30);
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseStaticFiles();
app.UseAntiforgery();

app.MapGet("/favicon.ico", () => Results.Redirect("/favicon.png"));

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
