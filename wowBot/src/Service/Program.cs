using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using cn.felix.wowBot.Agent.Database;
using cn.felix.wowBot.Service.Authentication;
using cn.felix.wowBot.Service.Users;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace cn.felix.wowBot.Service;

public class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddControllers();
        builder.Services.AddDatabase(builder.Configuration);
        builder.Services.AddScoped<Auctions.AuctionImportService>();
        builder.Services.AddScoped<UserAgent>();
        builder.Services.AddScoped<UserManagementService>();
        var jwt = JwtSettings.Load(builder.Configuration, builder.Environment);
        builder.Services.AddSingleton(jwt);
        builder.Services.AddScoped<TokenService>();
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true, ValidIssuer = jwt.Issuer,
                    ValidateAudience = true, ValidAudience = jwt.Audience,
                    ValidateIssuerSigningKey = true, IssuerSigningKey = jwt.SecurityKey,
                    ValidateLifetime = true, RequireExpirationTime = true, RequireSignedTokens = true,
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ClockSkew = TimeSpan.Zero, NameClaimType = "name", RoleClaimType = "role"
                };
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        var tokens = context.HttpContext.RequestServices.GetRequiredService<TokenService>();
                        if (context.Principal is null || !await tokens.IsActiveAsync(context.Principal, context.HttpContext.RequestAborted))
                            context.Fail("登录会话已失效。");
                    }
                };
            });
        builder.Services.AddAuthorization(options =>
        {
            options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
            options.AddPolicy("Administrator", policy => policy.RequireAuthenticatedUser().RequireClaim("role", "Administrator"));
        });
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen(options =>
        {
            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT",
                Description = "调用 /api/auth/login 获取 accessToken 后填入。"
            });
            options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", document)] = []
            });
            options.OperationFilter<AllowAnonymousSwaggerOperationFilter>();
        });
        var app = builder.Build();
        if (builder.Environment.IsDevelopment() && string.IsNullOrWhiteSpace(jwt.SigningKey))
            app.Logger.LogWarning("使用临时 JWT 开发密钥；重启后 access token 失效，可使用 refresh token 重新获取。");
        if (app.Configuration.GetValue("Swagger:Enabled", app.Environment.IsDevelopment()))
        {
            app.UseSwagger();
            app.UseSwaggerUI();
        }
        app.UseHttpsRedirection();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        app.Run();
    }
}

public sealed class AllowAnonymousSwaggerOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var isAnonymous = context.MethodInfo.IsDefined(typeof(AllowAnonymousAttribute), inherit: true)
            || context.MethodInfo.DeclaringType?.IsDefined(typeof(AllowAnonymousAttribute), inherit: true) == true;
        if (isAnonymous) operation.Security?.Clear();
    }
}
