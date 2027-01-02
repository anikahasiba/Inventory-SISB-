using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using SISB.DataAccess;
using SISB.Entities;
using SISB.Entities.Forecasting;
using SISB.Facade;
using SISB.Facade.Implementation;
using SISB.Facade.Interface;
using SISB.Web.UI.Security;
using SISB.Web.UI.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "RequestVerificationToken";
});

builder.Services.AddAuthorization(options =>
{
    // Every endpoint requires authentication unless it explicitly opts into anonymous access.
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

builder.Services.AddSmartStockFacade(builder.Configuration);

builder.Services.Configure<DemandForecastOptions>(
    builder.Configuration.GetSection("DemandForecasting"));

builder.Services.AddHttpClient<ISisbMlClient, SisbMlClient>((serviceProvider, client) =>
{
    var options = serviceProvider.GetRequiredService<IOptions<DemandForecastOptions>>().Value;
    if (!Uri.TryCreate(options.ApiBaseUrl, UriKind.Absolute, out var baseAddress))
        throw new InvalidOperationException("DemandForecasting:ApiBaseUrl must be an absolute URL.");

    client.BaseAddress = baseAddress;
    client.Timeout = TimeSpan.FromSeconds(120);
});

builder.Services.AddHttpClient<IInventoryAssistantService, InventoryAssistantApiClient>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(100);
});

builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.User.RequireUniqueEmail = true;

        options.Password.RequiredLength = 12;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = true;

        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);

        // Public registration is enabled; AccountController always assigns Sales Staff.
        options.SignIn.RequireConfirmedEmail = false;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

builder.Services.Configure<SecurityStampValidatorOptions>(options =>
{
    options.ValidationInterval = TimeSpan.FromMinutes(1);
});

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.Cookie.Name = "SISB.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    // Keep authentication cookies HTTPS-only by default. For temporary HTTP-only
    // hosting/testing, set Authentication__CookieSecurePolicy=SameAsRequest.
    // Remove that override and retain Always once HTTPS is enabled.
    var cookieSecurePolicySetting = builder.Configuration["Authentication:CookieSecurePolicy"];
    var cookieSecurePolicy = CookieSecurePolicy.Always;
    if (!string.IsNullOrWhiteSpace(cookieSecurePolicySetting) &&
        (!Enum.TryParse(cookieSecurePolicySetting, ignoreCase: true, out cookieSecurePolicy) ||
         cookieSecurePolicy is not (CookieSecurePolicy.Always or CookieSecurePolicy.SameAsRequest)))
    {
        throw new InvalidOperationException(
            "Authentication:CookieSecurePolicy must be Always or SameAsRequest.");
    }
    options.Cookie.SecurePolicy = cookieSecurePolicy;
    options.SlidingExpiration = true;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);

    // Preserve Identity's security-stamp validator, then reject deactivated users immediately.
    var identityValidator = options.Events.OnValidatePrincipal;
    options.Events.OnValidatePrincipal = async context =>
    {
        if (identityValidator != null)
            await identityValidator(context);

        if (context.Principal?.Identity?.IsAuthenticated != true)
            return;

        var userManager = context.HttpContext.RequestServices
            .GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.GetUserAsync(context.Principal);

        if (user == null || !user.IsActive)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
        }
    };
});

var app = builder.Build();

await SeedIdentityAsync(app);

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

// Supplier identities are restricted to their portal even if an older internal
// controller has only a generic [Authorize] attribute.
app.Use(async (context, next) =>
{
    if (context.User.Identity?.IsAuthenticated == true &&
        context.User.IsInRole(SisbRoles.Supplier))
    {
        var requestPath = context.Request.Path;
        var isSupplierRoute =
            requestPath.StartsWithSegments("/SupplierPortal") ||
            requestPath.Equals("/Account/Logout", StringComparison.OrdinalIgnoreCase) ||
            requestPath.Equals("/Account/AccessDenied", StringComparison.OrdinalIgnoreCase);

        if (!isSupplierRoute)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }
    }

    await next();
});

app.UseAntiforgery();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();

static async Task SeedIdentityAsync(WebApplication app)
{
    await using var scope = app.Services.CreateAsyncScope();
    var services = scope.ServiceProvider;
    var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
    var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();

    foreach (var roleName in SisbRoles.All)
    {
        if (await roleManager.RoleExistsAsync(roleName))
            continue;

        var roleResult = await roleManager.CreateAsync(new IdentityRole(roleName));
        if (!roleResult.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not create the '{roleName}' role: " +
                string.Join("; ", roleResult.Errors.Select(e => e.Description)));
        }
    }

    var owners = await userManager.GetUsersInRoleAsync(SisbRoles.Owner);
    if (owners.Any(user => user.IsActive))
        return;

    var email = app.Configuration["BootstrapOwner:Email"]?.Trim();
    var password = app.Configuration["BootstrapOwner:Password"];
    var fullName = app.Configuration["BootstrapOwner:FullName"]?.Trim();

    if (string.IsNullOrWhiteSpace(email) ||
        string.IsNullOrWhiteSpace(password) ||
        string.IsNullOrWhiteSpace(fullName))
    {
        app.Logger.LogWarning(
            "No active Owner account exists. Configure BootstrapOwner:Email, " +
            "BootstrapOwner:Password and BootstrapOwner:FullName in User Secrets " +
            "to create the first Owner.");
        return;
    }

    var existingUser = await userManager.FindByEmailAsync(email);
    if (existingUser != null)
    {
        if (!await userManager.IsInRoleAsync(existingUser, SisbRoles.Owner))
        {
            throw new InvalidOperationException(
                "BootstrapOwner email already belongs to a non-Owner account. " +
                "Use a dedicated email address or grant the Owner role through a controlled process.");
        }

        app.Logger.LogError(
            "An Owner account exists but is inactive. It was not reactivated automatically. " +
            "Restore access through an approved administrative process.");
        return;
    }

    var owner = new ApplicationUser
    {
        FullName = fullName,
        Email = email,
        UserName = email,
        EmailConfirmed = true,
        IsActive = true,
        LockoutEnabled = true,
        CreatedAt = DateTime.UtcNow
    };

    var createResult = await userManager.CreateAsync(owner, password);
    if (!createResult.Succeeded)
    {
        throw new InvalidOperationException(
            "Bootstrap Owner creation failed: " +
            string.Join("; ", createResult.Errors.Select(e => e.Description)));
    }

    var roleAssignment = await userManager.AddToRoleAsync(owner, SisbRoles.Owner);
    if (!roleAssignment.Succeeded)
    {
        await userManager.DeleteAsync(owner);
        throw new InvalidOperationException(
            "Bootstrap Owner role assignment failed: " +
            string.Join("; ", roleAssignment.Errors.Select(e => e.Description)));
    }

    app.Logger.LogInformation("The first Owner account was created from BootstrapOwner configuration.");
}
