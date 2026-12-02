using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using SISB.DataAccess;
using SISB.Entities;
using SISB.Facade;
using SISB.Web.UI.Services;

public partial class Program
{
    private static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});
builder.Services.AddSmartStockFacade(builder.Configuration);
builder.Services.AddHttpClient<IInventoryAssistantService, OpenAiInventoryAssistantService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(60);
});

builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = true;
        options.User.RequireUniqueEmail = true;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

        builder.Services.ConfigureApplicationCookie(options =>
        {
            options.LoginPath = "/Account/Login";
            options.AccessDeniedPath = "/Account/AccessDenied";
            options.Cookie.Name = "SISB.Auth";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.SlidingExpiration = true;
            options.ExpireTimeSpan = TimeSpan.FromHours(8);

    options.Events.OnValidatePrincipal = async context =>
    {
        var userManager = context.HttpContext.RequestServices
            .GetRequiredService<UserManager<ApplicationUser>>();
        var user = context.Principal == null
            ? null
            : await userManager.GetUserAsync(context.Principal);

                if (user == null || !user.IsActive)
                {
                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                }
            };
        });

        var app = builder.Build();

await using (var identityScope = app.Services.CreateAsyncScope())
{
    var services = identityScope.ServiceProvider;
    var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
    var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();

    foreach (var roleName in new[] { "Owner", "Manager", "Sales Staff", "Customer" })
    {
        if (!await roleManager.RoleExistsAsync(roleName))
        {
            var roleResult = await roleManager.CreateAsync(new IdentityRole(roleName));
            if (!roleResult.Succeeded)
                throw new InvalidOperationException(
                    $"Could not create role {roleName}: " +
                    string.Join("; ", roleResult.Errors.Select(e => e.Description)));
        }
    }

    // Create the first Owner only when all credentials are explicitly configured.
    // Missing secrets must not prevent the application from starting.
    var owners = await userManager.GetUsersInRoleAsync("Owner");
    var hasActiveOwner = owners.Any(u => u.IsActive);

    if (!hasActiveOwner)
    {
        var email = builder.Configuration["BootstrapOwner:Email"];
        var password = builder.Configuration["BootstrapOwner:Password"];
        var fullName = builder.Configuration["BootstrapOwner:FullName"];

        var bootstrapConfigured =
            !string.IsNullOrWhiteSpace(email) &&
            !string.IsNullOrWhiteSpace(password) &&
            !string.IsNullOrWhiteSpace(fullName);

        if (bootstrapConfigured)
        {
            var existingUser = await userManager.FindByEmailAsync(email!.Trim());
            if (existingUser != null)
            {
                throw new InvalidOperationException(
                    "BootstrapOwner email already belongs to an account that is not an Owner. " +
                    "Use a new email address or grant the Owner role through a controlled database operation.");
            }

            var owner = new ApplicationUser
            {
                FullName = fullName!.Trim(),
                Email = email!.Trim(),
                UserName = email.Trim(),
                EmailConfirmed = true,
                IsActive = true
            };

            var createOwner = await userManager.CreateAsync(owner, password!);
            if (!createOwner.Succeeded)
                throw new InvalidOperationException(
                    "Bootstrap Owner creation failed: " +
                    string.Join("; ", createOwner.Errors.Select(e => e.Description)));

            var assignOwner = await userManager.AddToRoleAsync(owner, "Owner");
            if (!assignOwner.Succeeded)
            {
                await userManager.DeleteAsync(owner);
                throw new InvalidOperationException(
                    "Bootstrap Owner role assignment failed: " +
                    string.Join("; ", assignOwner.Errors.Select(e => e.Description)));
            }
        }
        else
        {
            app.Logger.LogWarning(
                "No active Owner exists and BootstrapOwner credentials are not configured. " +
                "Application startup will continue; create or provision an Owner securely before using administrative features.");
        }
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

        app.UseHttpsRedirection();
        app.UseStaticFiles();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();

        app.MapControllerRoute(
            name: "default",
            pattern: "{controller=Home}/{action=Index}/{id?}");

        app.Run();
    }
}