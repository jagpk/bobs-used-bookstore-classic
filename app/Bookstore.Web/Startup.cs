using Microsoft.AspNetCore.Owin;
using Microsoft.Owin;
using Owin;
using NLog;
using NLog.Config;
using NLog.Targets;
using System;
using Autofac;
using Autofac.Integration.Owin;

[assembly: OwinStartup(typeof(Bookstore.Web.Startup))]

namespace Bookstore.Web
{
    public static class AuthenticationConfig
    {
        public static void ConfigureAuthentication(IAppBuilder app)
        {
            // Configure authentication settings
            LogManager.GetCurrentClassLogger().Info("Authentication configured");
        }
    }

    public static class LoggingSetup
    {
        public static void ConfigureLogging()
        {
            // Configure NLog
            var config = new LoggingConfiguration();

            // Create targets
            var consoleTarget = new ConsoleTarget("console")
            {
                Layout = "${date:format=yyyy-MM-dd HH\\:mm\\:ss} ${level:uppercase=true} ${message} ${exception:format=tostring}"
            };

            // Add targets to configuration
            config.AddTarget(consoleTarget);

            // Add rules
            config.AddRule(LogLevel.Info, LogLevel.Fatal, consoleTarget);

            // Apply config
            LogManager.Configuration = config;

            LogManager.GetCurrentClassLogger().Info("Logging initialized");
        }
    }

    public static class ConfigurationSetup
    {
        public static void ConfigureConfiguration()
        {
            // Configure application settings
            LogManager.GetCurrentClassLogger().Info("Configuration initialized");
        }
    }

    public static class DependencyInjectionSetup
    {
        public static void ConfigureDependencyInjection(IAppBuilder app)
        {
            // Create and configure the Autofac container
            var builder = new ContainerBuilder();

            // Register your dependencies here
            // Example: builder.RegisterType<YourService>().As<IYourService>();

            // Build the container
            var container = builder.Build();

            // Set the application container
            app.UseAutofacMiddleware(container);

            LogManager.GetCurrentClassLogger().Info("Dependency injection configured");
        }
    }

    public class Startup
    {
        public void Configuration(IAppBuilder app)
        {
            LoggingSetup.ConfigureLogging();

            ConfigurationSetup.ConfigureConfiguration();

            DependencyInjectionSetup.ConfigureDependencyInjection(app);

            AuthenticationConfig.ConfigureAuthentication(app);
        }
    }
}