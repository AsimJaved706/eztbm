using System;
using Microsoft.AspNetCore.Builder;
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
