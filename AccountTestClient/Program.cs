using DFCommonLib.Config;
using DFCommonLib.Logger;
using DFCommonLib.Utils;
using AccountTestClient;
using AccountClientModule.Client;

namespace TestAccountClient
{
    public class Program
    {
        public static string AppName = "DFCommonLib.TestApp";

        public static void Main(string[] args)
        {
            // Resolve Config/appsettings.<env>.json relative to the build output, regardless of where the app is started from.
            Directory.SetCurrentDirectory(AppContext.BaseDirectory);

            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                Args = args,
                ContentRootPath = AppContext.BaseDirectory
            });

            var env = builder.Environment.EnvironmentName;
            var configFile = Path.Combine(AppContext.BaseDirectory, "Config", $"appsettings.{env}.json");
            // AddJsonFile resolves paths relative to the content root (AppContext.BaseDirectory); rooted paths are rejected.
            var relativeConfigFile = Path.Combine("Config", $"appsettings.{env}.json");

            builder.Configuration
                .AddJsonFile(relativeConfigFile, optional: true, reloadOnChange: false)
                .AddEnvironmentVariables()
                .AddCommandLine(args);

            ConfigureServices(builder.Services);

            var app = builder.Build();

            LogConfiguration(env, configFile);

            ConfigurePipeline(app);

            try
            {
                IConfigurationHelper configuration = DFServices.GetService<IConfigurationHelper>();
                IAccountClient accountClient = DFServices.GetService<IAccountClient>();

                var program = new AccountClientProgram(accountClient, configuration);
                program.Run();

                app.Run();
            }
            catch (Exception ex)
            {
                DFLogger.LogOutput(DFLogLevel.WARNING, "Startup", ex.ToString());
            }
        }

        private static void ConfigureServices(IServiceCollection services)
        {
            services.AddSingleton<IConfigurationHelper, ConfigurationHelper<TestAccountConfig>>();

            new DFServices(services)
                .SetupLogger()
                .LogToConsole(DFLogLevel.INFO);

            services.AddTransient<IAccountClientProgram, AccountClientProgram>();
            AccountClient.SetupService(services);

            // Previously Startup.ConfigureServices
            DFServices.Create(services);

            services.AddControllers();
            services.AddMvc();

            // register the swagger generator
            services.AddSwaggerGen();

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

        private static void ConfigurePipeline(WebApplication app)
        {
            // Previously Startup.Configure
            if (app.Environment.IsDevelopment())
            {
                app.UseDeveloperExceptionPage();
            }

            app.UseHttpsRedirection();
            app.UseRouting();
            app.UseSession();

            app.UseSwagger();
            app.UseSwaggerUI(c =>
            {
                c.SwaggerEndpoint("/swagger/v1/swagger.json", "My API V1");
                c.RoutePrefix = string.Empty;
            });

            app.MapControllers();
        }

        private static void LogConfiguration(string env, string configFile)
        {
            DFLogger.LogOutput(DFLogLevel.INFO, "Startup",
                $"Loading configuration for environment '{env}': Config/appsettings.{env}.json");

            if (!File.Exists(configFile))
            {
                DFLogger.LogOutput(DFLogLevel.WARNING, "Startup",
                    $"Configuration file not found: {configFile}. Copy config/AccountTestClient/appsettings.{env}.json.example to config/AccountTestClient/appsettings.{env}.json and rebuild.");
                return;
            }

            try
            {
                var configHelper = DFServices.GetService<IConfigurationHelper>();
                var config = configHelper.Settings as TestAccountConfig;
                // Only the endpoint is logged; ClientSecret must never be written to the log.
                var baseUrl = config?.AccountServer?.BaseUrl;
                DFLogger.LogOutput(DFLogLevel.INFO, "Startup",
                    $"AccountServer BaseUrl: {(string.IsNullOrEmpty(baseUrl) ? "<not set>" : baseUrl)}");
            }
            catch (Exception ex)
            {
                DFLogger.LogOutput(DFLogLevel.WARNING, "Startup", $"Could not read configuration: {ex.Message}");
            }
        }
    }
}
