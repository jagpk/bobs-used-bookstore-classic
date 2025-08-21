
    using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.HttpsPolicy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Http;
using WebOptimizer;
using System.Data.Entity;
using Newtonsoft.Json;
using Amazon.S3;
using Amazon.S3.Model;
using System.IO;
using NLog.Extensions.Logging;
using Microsoft.AspNetCore.Mvc.NewtonsoftJson;

namespace Bookstore
{
    // Interface for file service operations
    public interface IFileService
    {
        Task<string> UploadFileAsync(Stream fileStream, string fileName, string contentType);
        Task<Stream> DownloadFileAsync(string fileName);
        Task DeleteFileAsync(string fileName);
        string GetFileUrl(string fileName);
    }

    // AWS S3 implementation of IFileService
    public class AwsFileService : IFileService
    {
        private readonly string _bucketName;
        private readonly string _cloudFrontDomain;
        private readonly IAmazonS3 _s3Client;

        public AwsFileService(string bucketName, string cloudFrontDomain)
        {
            _bucketName = bucketName;
            _cloudFrontDomain = cloudFrontDomain;
            _s3Client = new AmazonS3Client();
        }

        public async Task<string> UploadFileAsync(Stream fileStream, string fileName, string contentType)
        {
            var request = new PutObjectRequest
            {
                BucketName = _bucketName,
                Key = fileName,
                InputStream = fileStream,
                ContentType = contentType
            };

            await _s3Client.PutObjectAsync(request);
            return GetFileUrl(fileName);
        }

        public async Task<Stream> DownloadFileAsync(string fileName)
        {
            var request = new GetObjectRequest
            {
                BucketName = _bucketName,
                Key = fileName
            };

            var response = await _s3Client.GetObjectAsync(request);
            return response.ResponseStream;
        }

        public async Task DeleteFileAsync(string fileName)
        {
            var request = new DeleteObjectRequest
            {
                BucketName = _bucketName,
                Key = fileName
            };

            await _s3Client.DeleteObjectAsync(request);
        }

        public string GetFileUrl(string fileName)
        {
            if (!string.IsNullOrEmpty(_cloudFrontDomain))
            {
                return $"https://{_cloudFrontDomain}/{fileName}";
            }

            return $"https://{_bucketName}.s3.amazonaws.com/{fileName}";
        }
    }

    // Local file system implementation of IFileService
    public class LocalFileService : IFileService
    {
        private readonly string _basePath;
        private readonly string _baseUrl;

        public LocalFileService()
        {
            _basePath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "uploads");
            _baseUrl = "/uploads";

            if (!Directory.Exists(_basePath))
            {
                Directory.CreateDirectory(_basePath);
            }
        }

        public async Task<string> UploadFileAsync(Stream fileStream, string fileName, string contentType)
        {
            var filePath = Path.Combine(_basePath, fileName);

using (var fileStream2 = new FileStream(filePath, FileMode.Create))
            {
                await fileStream.CopyToAsync(fileStream2);
            }

            return GetFileUrl(fileName);
        }

        public Task<Stream> DownloadFileAsync(string fileName)
        {
            var filePath = Path.Combine(_basePath, fileName);
            var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read);
            return Task.FromResult<Stream>(stream);
        }

        public Task DeleteFileAsync(string fileName)
        {
            var filePath = Path.Combine(_basePath, fileName);
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }
            return Task.CompletedTask;
        }

        public string GetFileUrl(string fileName)
        {
            return $"{_baseUrl}/{fileName}";
        }
    }

    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Add configuration sources
            builder.Configuration.AddJsonFile("appsettings.json", optional: false, reloadOnChange: true);
            builder.Configuration.AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.json", optional: true, reloadOnChange: true);
            builder.Configuration.AddEnvironmentVariables();

            // Configure logging
            builder.Logging.ClearProviders();
            builder.Logging.AddConsole();
            builder.Logging.AddDebug();
            builder.Logging.AddNLog();

            // Store configuration in static ConfigurationManager
            ConfigurationManager.Configuration = builder.Configuration;

            // Configure database connection from Web.config
            // EF6 doesn't use AddDbContext - we'll configure the connection string via app settings
// The DbContext will be created using the connection string when needed
            System.Data.Entity.Database.SetInitializer(new System.Data.Entity.CreateDatabaseIfNotExists<System.Data.Entity.DbContext>());
            var connectionString = builder.Configuration.GetConnectionString("BookstoreDatabaseConnection");
            // Connection string will be used by DbContext at runtime

            // Add services to the container (formerly ConfigureServices)
            builder.Services.AddControllersWithViews()
                .AddNewtonsoftJson(options =>
                {
                    options.SerializerSettings.ReferenceLoopHandling = ReferenceLoopHandling.Ignore;
                });

            // Client validation settings
            builder.Services.AddMvc(options =>
            {
                // Add global filters here if needed
            }).AddViewOptions(options =>
            {
                options.HtmlHelperOptions.ClientValidationEnabled =
                    bool.Parse(builder.Configuration["ClientValidationEnabled"] ?? "true");
            });

            // Register areas
            builder.Services.Configure<RouteOptions>(options =>
            {
                options.LowercaseUrls = true;
                options.AppendTrailingSlash = true;
            });

            // Configure application services based on settings
            ServiceConfiguration.ConfigureApplicationServices(builder.Services, builder.Configuration);

            // Bundle configuration will be handled by WebOptimizer in ASP.NET Core
            builder.Services.AddWebOptimizer(pipeline =>
            {
                // Configure bundles here (equivalent to BundleConfig.RegisterBundles)
            });

            var app = builder.Build();

            // Configure the HTTP request pipeline (formerly Configure method)
            var environment = app.Configuration["Environment"] ?? app.Environment.EnvironmentName;
            if (environment.Equals("Development", StringComparison.OrdinalIgnoreCase) || app.Environment.IsDevelopment())
            {
                app.UseDeveloperExceptionPage();
            }
            else
            {
                app.UseExceptionHandler("/Home/Error");
                // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
                app.UseHsts();
            }

            // Global error handling
            app.UseExceptionHandler(errorApp =>
            {
                errorApp.Run(async context =>
                {
                    var logger = context.RequestServices.GetRequiredService<ILogger<Program>>();
                    var exceptionHandlerPathFeature = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerPathFeature>();
                    var exception = exceptionHandlerPathFeature?.Error;

                    logger.LogError(exception, "An unhandled exception occurred");

                    await context.Response.WriteAsync("An error occurred. Please try again later.");
                });
            });

            app.UseHttpsRedirection();
            app.UseStaticFiles();
            app.UseWebOptimizer(); // For bundling and minification

            app.UseRouting();

            app.UseAuthentication();
            app.UseAuthorization();

            app.UseEndpoints(endpoints =>
            {
                // Register routes (equivalent to RouteConfig.RegisterRoutes)
                endpoints.MapControllerRoute(
                    name: "default",
                    pattern: "{controller=Home}/{action=Index}/{id?}");

                // Area registration
                endpoints.MapControllerRoute(
                    name: "areas",
                    pattern: "{area:exists}/{controller=Home}/{action=Index}/{id?}");
            });

            app.Run();
        }
    }

    public class ConfigurationManager
    {
        public static IConfiguration Configuration { get; set; }
    }

    /// <summary>
    /// Helper methods for configuring application services
    /// </summary>
    public static class ServiceConfiguration
    {
        public static void ConfigureApplicationServices(IServiceCollection services, IConfiguration configuration)
        {
            var authService = configuration["Services/Authentication"] ?? "local";
            var dbService = configuration["Services/Database"] ?? "local";
            var fileService = configuration["Services/FileService"] ?? "local";
            var imageValidationService = configuration["Services/ImageValidationService"] ?? "local";
            var loggingService = configuration["Services/LoggingService"] ?? "local";

            // Configure services based on settings
            if (authService == "aws")
            {
                // Configure AWS Cognito authentication
                services.AddAuthentication(options =>
                {
                    // Configure authentication options
                })
                .AddOpenIdConnect(options =>
                {
                    options.ClientId = configuration["Authentication/Cognito/LocalClientId"];
                    options.MetadataAddress = configuration["Authentication/Cognito/MetadataAddress"];
                    // Additional Cognito configuration
                });
            }
            else
            {
                // Configure local authentication
                services.AddAuthentication(options =>
                {
                    // Configure local authentication options
                });
            }

            // Configure file services
            if (fileService == "aws")
            {
                // Configure AWS S3 file storage
                services.AddSingleton<IFileService>(sp => new AwsFileService(
                    configuration["Files/BucketName"],
                    configuration["Files/CloudFrontDomain"]
                ));
            }
            else
            {
                // Configure local file storage
                services.AddSingleton<IFileService, LocalFileService>();
            }

            // Configure additional services based on settings
        }
    }
}