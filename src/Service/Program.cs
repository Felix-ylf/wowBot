using Serilog;
using Microsoft.Extensions.AI;
using OpenAI;
using System.ClientModel;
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
        using var logger = new LoggerConfiguration()
            .ReadFrom.Configuration(builder.Configuration)
            .CreateLogger();
        builder.Logging.ClearProviders();
        builder.Logging.AddSerilog(logger, dispose: false);
        builder.Services.AddControllers();
        var audioOptions = builder.Configuration.GetSection("Assistant:AudioInput").Get<Assistant.AssistantAudioOptions>() ?? new();
        if (audioOptions.Enabled && audioOptions.Protocol != "OpenAIChatCompletions")
            throw new InvalidOperationException("Assistant:AudioInput:Protocol 目前支持 OpenAIChatCompletions；其他协议需注册对应 IChatClient 适配器。");
        builder.Services.AddSingleton(audioOptions);
        var searchOptions = builder.Configuration.GetSection("Assistant:WebSearch").Get<Assistant.AssistantSearchOptions>() ?? new();
        builder.Services.AddSingleton(searchOptions);
        builder.Services.AddHttpClient("assistant-search");
        builder.Services.AddScoped<Assistant.WebSearchTool>();
        if (builder.Configuration.GetValue<bool>("Assistant:Enabled"))
        {
            var endpoint = builder.Configuration["Assistant:Endpoint"];
            var model = builder.Configuration["Assistant:Model"];
            var apiKey = builder.Configuration["Assistant:ApiKey"];
            if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
                || (uri.Scheme != "https" && uri.Scheme != "http")
                || string.IsNullOrWhiteSpace(model) || model == "YOUR_TOOL_CALLING_MODEL"
                || string.IsNullOrWhiteSpace(apiKey))
                throw new InvalidOperationException("请配置 Assistant:Endpoint、Model 和 ApiKey 后启用 AI 助手。");
            builder.Services.AddSingleton<IChatClient>(_ =>
                new OpenAIClient(new ApiKeyCredential(apiKey), new OpenAIClientOptions { Endpoint = uri })
                    .GetChatClient(model).AsIChatClient());
        }
        builder.Services.AddScoped<Assistant.AssistantSql>();
        builder.Services.AddScoped<Assistant.AssistantService>();
        builder.Services.AddDatabase(builder.Configuration);
        builder.Services.AddScoped<Auctions.AuctionImportService>();
        builder.Services.AddScoped<UserAgent>();
        builder.Services.AddScoped<UserManagementService>();
        var jwt = JwtSettings.Load(builder.Configuration, builder.Environment);
        builder.Services.AddSingleton(jwt);
        builder.Services.AddScoped<TokenService>();
        builder.Services.AddHostedService<SessionCleanupService>();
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

