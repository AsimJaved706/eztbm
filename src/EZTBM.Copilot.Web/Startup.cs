using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using EZTBM.Copilot.Web.Services;

namespace EZTBM.Copilot.Web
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

            // Explicit SetApplicationName + PersistKeysToFileSystem (not left to ASP.NET Core's
            // auto-detection) -- this app's antiforgery tokens and session cookies both depend on
            // Data Protection, and letting the key repository/application discriminator be
            // auto-detected is the documented cause of "antiforgery token could not be decrypted"
            // failures in minimal Linux Docker images (the auto-derived discriminator is based on
            // IHostingEnvironment.ContentRootPath, and detection can silently fall back to a
            // non-persisted provider). The Linux path matches the bind-mounted volume in the live
            // deployment (docker run -v /opt/eztbm/web-keys:/root/.aspnet/DataProtection-Keys, see
            // README Part 3); local Windows dev keeps ASP.NET Core's default behavior.
            var dataProtection = services.AddDataProtection().SetApplicationName("EZTBM.Copilot.Web");
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                dataProtection.PersistKeysToFileSystem(new DirectoryInfo("/root/.aspnet/DataProtection-Keys"));

            // Server-side session holds UserId (brief 4.1 / plan section 5). No DB/AI packages in
            // this project at all.
            services.AddDistributedMemoryCache();
            services.AddSession(options =>
            {
                options.IdleTimeout = TimeSpan.FromHours(2);
                options.Cookie.HttpOnly = true;
            });

            // Typed HttpClient wrapper for AiService (plan section 5) -- the only thing in this
            // project that talks to AiService. The browser always calls Web controllers, never
            // AiService directly.
            services.AddHttpClient<AiServiceClient>(client =>
                AiServiceClientConfiguration.Configure(client, Configuration));
        }

        public void Configure(IApplicationBuilder app, IHostingEnvironment env)
        {
            if (!env.IsDevelopment())
            {
                app.UseExceptionHandler("/Login/Error");
            }

            // TLS termination is handled by the reverse proxy in front of this app in production
            // (Nginx) -- UseHttpsRedirection()/UseHsts() aren't available on plain netcoreapp2.0
            // (added in ASP.NET Core 2.1's Microsoft.AspNetCore.HttpsPolicy package).
            app.UseStaticFiles();

            // UseSession() must come before UseMvc() so Session is available to controllers and
            // the SessionAuthFilter.
            app.UseSession();

            app.UseMvc(routes =>
            {
                routes.MapRoute(
                    name: "default",
                    template: "{controller=Login}/{action=Index}/{id?}");
            });
        }
    }
}
