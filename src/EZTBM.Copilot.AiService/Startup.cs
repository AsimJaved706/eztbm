using System.IO;
using System.Runtime.InteropServices;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using EZTBM.Copilot.AiService.Access;
using EZTBM.Copilot.AiService.Auth;
using EZTBM.Copilot.AiService.Config;
using EZTBM.Copilot.AiService.Data;
using EZTBM.Copilot.AiService.Llm;
using EZTBM.Copilot.AiService.Orchestration;
using EZTBM.Copilot.AiService.Tools;

namespace EZTBM.Copilot.AiService
{
    public class Startup
    {
        public Startup(IConfiguration configuration)
        {
            Configuration = configuration;
        }

        public IConfiguration Configuration { get; }

        public void ConfigureServices(IServiceCollection services)
        {
            services.AddMvc();

            // Configuration-bound options (brief section 8 / plan section 4).
            services.Configure<OrchestrationOptions>(Configuration.GetSection(OrchestrationOptions.SectionName));
            services.Configure<RateCardOptions>(Configuration.GetSection(RateCardOptions.SectionName));

            services.AddSingleton<SystemPromptProvider>();

            // Explicit, so IDataProtectionProvider is guaranteed resolvable -- AiSettingsProvider
            // depends on it directly (see plan section 2).
            //
            // SetApplicationName + PersistKeysToFileSystem are also explicit (not left to ASP.NET
            // Core's auto-detection) -- the auto-derived application discriminator is based on
            // IHostingEnvironment.ContentRootPath, and auto-detected key storage can silently fall
            // back to an ephemeral (non-persisted, ContentRootPath-pinned) provider in a minimal
            // Linux Docker image. Pinning both explicitly is the documented fix for "antiforgery
            // token could not be decrypted" / encrypted-settings-can't-decrypt failures seen in
            // production container deployments. The Linux path matches the bind-mounted volume in
            // the live deployment (docker run -v /opt/eztbm/aiservice-keys:/root/.aspnet/DataProtection-Keys,
            // see README Part 3); local Windows dev keeps ASP.NET Core's default behavior.
            var dataProtection = services.AddDataProtection().SetApplicationName("EZTBM.Copilot.AiService");
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                dataProtection.PersistKeysToFileSystem(new DirectoryInfo("/root/.aspnet/DataProtection-Keys"));

            // Per-API-key fixed-window rate limiter (hand-rolled -- the built-in
            // Microsoft.AspNetCore.RateLimiting middleware doesn't exist before .NET 7), so one
            // caller can't exhaust the shared Anthropic quota for everyone else.
            services.AddSingleton<RateLimiter>();

            // Data access.
            services.AddScoped<IDbConnectionFactory, DbConnectionFactory>();
            services.AddScoped<ConversationRepository>();
            services.AddScoped<MessageRepository>();
            services.AddScoped<AiRequestLogRepository>();
            services.AddScoped<ApiCallLogRepository>();
            services.AddScoped<LookupRepository>();
            services.AddScoped<UserAdminRepository>();
            services.AddScoped<AppSettingsRepository>();
            services.AddScoped<DataImportRepository>();
            services.AddScoped<AiSettingsProvider>();
            services.AddScoped<UsageRepository>();
            services.AddScoped<UserScopeLoader>();

            // Tools (brief 5.2) -- registered individually so DI can build the ToolRegistry from all of them.
            services.AddScoped<ActualsAuthorizationResolver>();
            services.AddScoped<BudgetAuthorizationResolver>();
            services.AddScoped<ServiceTcoAuthorizationResolver>();
            services.AddScoped<ITool, GetUserAccessSummaryTool>();
            services.AddScoped<ITool, ResolveEntityTool>();
            services.AddScoped<ITool, GetActualsSummaryTool>();
            services.AddScoped<ITool, GetActualsBreakdownTool>();
            services.AddScoped<ITool, CompareActualsPeriodsTool>();
            services.AddScoped<ITool, GetBudgetSummaryTool>();
            services.AddScoped<ITool, GetServiceTcoTool>();
            services.AddScoped<ToolRegistry>();

            // LLM client + orchestrator.
            services.AddScoped<ILlmClient, AnthropicLlmClient>();
            services.AddScoped<ChatOrchestrator>();
        }

        public void Configure(IApplicationBuilder app, IHostingEnvironment env)
        {
            app.UseMiddleware<GlobalExceptionMiddleware>();
            app.UseMiddleware<RateLimitMiddleware>();
            app.UseMiddleware<ApiKeyMiddleware>();
            app.UseMvc();
        }
    }
}
