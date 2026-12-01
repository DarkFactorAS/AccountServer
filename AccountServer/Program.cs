using System;
using System.IO;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using AccountServer.Repository;
using AccountServer.Provider;
using AccountServer.Model;

using DFCommonLib.Config;
using DFCommonLib.Logger;
using DFCommonLib.Utils;

using DarkFactor.MailClient;
using DFCommonLib.DataAccess;
using DFCommonLib.HttpApi.OAuth2;

namespace AccountServer
{
    public class Program
    {
        public static string AppName = "AccountServer";
        public static string AppVersion = "1.3.0";

        static void Main(string[] args)
        {
            // Resolve Config/ and other content relative to the build output, regardless of where
            // the app was started from (repo root, project folder or the bin folder).
            Directory.SetCurrentDirectory(AppContext.BaseDirectory);

            var builder = WebApplication.CreateBuilder(args);
            var environmentName = builder.Environment.EnvironmentName;
            var configFileName = $"appsettings.{environmentName}.json";
            // Linux file systems are case-sensitive, but environment names may differ in case from the
            // file on disk (e.g. ASPNETCORE_ENVIRONMENT=production vs appsettings.Production.json).
            // Use the on-disk file name when it matches case-insensitively.
            var configDirectory = Path.Combine(AppContext.BaseDirectory, "Config");
            if (Directory.Exists(configDirectory))
            {
                foreach (var existingFile in Directory.GetFiles(configDirectory, "appsettings.*.json"))
                {
                    var existingName = Path.GetFileName(existingFile);
                    if (string.Equals(existingName, configFileName, StringComparison.OrdinalIgnoreCase))
                    {
                        configFileName = existingName;
                        break;
                    }
                }
            }
            // AddJsonFile resolves paths relative to the content root (the base directory set above);
            // the physical file provider rejects rooted paths, so pass a relative one.
            var relativeConfigPath = Path.Combine("Config", configFileName);
            var configFilePath = Path.Combine(AppContext.BaseDirectory, relativeConfigPath);

            builder.Configuration
                .AddJsonFile(relativeConfigPath, optional: true, reloadOnChange: false)
                .AddEnvironmentVariables()
                .AddCommandLine(args);

            // DFServices (LogToMySQL) reads the config file while services are registered, which
            // throws before the logger exists when the file is missing; say why up front.
            if (!File.Exists(configFilePath))
            {
                Console.Error.WriteLine(
                    $"[WARNING ][Startup] Configuration file for environment '{environmentName}' not found: {configFilePath}");
            }

            ConfigureServices(builder.Services);

            var app = builder.Build();

            IDFLogger<Program> logger = new DFLogger<Program>();
            logger.Startup(AppName, AppVersion);

            ConfigurePipeline(app);

            try
            {
                DFLogger.LogOutput(DFLogLevel.INFO, "Startup",
                    $"Loading configuration for environment '{environmentName}': Config/{configFileName}");
                if (!File.Exists(configFilePath))
                {
                    DFLogger.LogOutput(DFLogLevel.WARNING, "Startup",
                        $"Configuration file '{configFilePath}' does not exist. Copy config/AccountServer/{configFileName}.example to config/AccountServer/{configFileName} and rebuild.");
                }

                IConfigurationHelper configurationHelper = DFServices.GetService<IConfigurationHelper>();
                var config = configurationHelper.Settings as AccountConfig;
                var db = config?.DatabaseConnection;
                // Never log the username or password.
                DFLogger.LogOutput(DFLogLevel.INFO, "Startup",
                    $"Connecting to database '{db?.Database}' at {db?.Server}:{db?.Port}.");

                // Run database script
                IStartupDatabasePatcher startupRepository = DFServices.GetService<IStartupDatabasePatcher>();
                startupRepository.WaitForConnection();
                if (startupRepository.RunPatcher())
                {
                    DFLogger.LogOutput(DFLogLevel.INFO, "Startup", "Database patcher ran successfully");
                }
                else
                {
                    DFLogger.LogOutput(DFLogLevel.ERROR, "Startup", "Database patcher failed");
                    Environment.Exit(1);
                    return;
                }

                app.Run();
            }
            catch (Exception ex)
            {
                DFLogger.LogOutput(DFLogLevel.WARNING, "Startup", ex.ToString());
            }
        }

        private static void ConfigureServices(IServiceCollection services)
        {
            services.AddSingleton<IConfigurationHelper, ConfigurationHelper<AccountConfig>>();

            new DFServices(services)
                .SetupLogger()
                .SetupMySql()
                .LogToConsole(DFLogLevel.INFO)
                .LogToMySQL(DFLogLevel.WARNING)
                .LogToEvent(DFLogLevel.ERROR, AppName);

            services.AddTransient<IStartupDatabasePatcher, AccountDatabasePatcher>();
            services.AddTransient<IAccountSessionProvider, AccountSessionProvider>();
            services.AddTransient<IAccountRepository, AccountRepository>();
            services.AddTransient<IAccountProvider, AccountProvider>();
            services.AddSingleton<IHttpContextAccessor, HttpContextAccessor>();
            OAuth2Server.SetupService(services);
            MailClient.SetupService(services);

            // Previously Startup.ConfigureServices
            DFServices.Create(services);

            services.AddMvc();

            // register the swagger generator
            OAuth2Server.SetupSwaggerApi(AppName, services);

            services.AddSession(options =>
            {
                // Set a short timeout for easy testing.
                options.IdleTimeout = TimeSpan.FromMinutes(20);
                options.Cookie.HttpOnly = true;
                // Make the session cookie essential
                options.Cookie.IsEssential = true;
            });

            services.AddHttpContextAccessor();
        }

        // Previously Startup.Configure
        private static void ConfigurePipeline(WebApplication app)
        {
            if (app.Environment.IsDevelopment())
            {
                app.UseDeveloperExceptionPage();
            }

            app.UseRouting();
            app.UseSession();

            app.UseAuthentication();
            app.UseAuthorization();

            app.UseSwagger();
            app.UseSwaggerUI(c =>
            {
                c.SwaggerEndpoint("/swagger/v1/swagger.json", "My API V1");
                c.RoutePrefix = string.Empty;
            });

#pragma warning disable ASP0014 // Keep explicit UseRouting/UseEndpoints ordering from the former Startup.
            app.UseEndpoints(endpoints =>
            {
                endpoints.MapControllers();
            });
#pragma warning restore ASP0014
        }
    }
}
