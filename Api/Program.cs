using System.IdentityModel.Tokens.Jwt;
using System.Text;
using System.Text.Json.Serialization.Metadata;
using Api.BackgroundTasks;
using Api.Converters;
using Api.Helpers;
using Api.Middlewares;
using Application.Auth.Commands.Register;
using Application.Badges;
using Application.Badges.Strategies;
using Application.Common.Behaviors;
using Application.Common.Interfaces;
using Application.Common.Interfaces.Badges;
using Application.Common.Interfaces.Email;
using Application.Common.Interfaces.Notifications;
using Application.FriendInvitations.Commands.UpdateInvitationStatus;
using Application.FriendInvitations.Commands.UpdateInvitationStatus.Strategies;
using Application.Quests;
using Application.Quests.Services;
using Application.Statistics.Calculators;
using Application.UserProfiles.Nickname;
using Domain.Common;
using Domain.Interfaces;
using Domain.Interfaces.Authentication;
using Domain.Models;
using FluentValidation;
using Infrastructure.Authentication;
using Infrastructure.Email;
using Infrastructure.Email.Senders;
using Infrastructure.Notifications;
using Infrastructure.Persistence;
using Infrastructure.Photos;
using Infrastructure.Services;
using Mapster;
using MapsterMapper;
using MediatR;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using NodaTime;
using Serilog;

namespace Api
{
    public class Program
    {
        public static async Task Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Load configuration for the current environment
            builder.Configuration
                .SetBasePath(Directory.GetCurrentDirectory())
                .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
                .AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.json", optional: true)
                .AddEnvironmentVariables();

            // Built from the loaded configuration, so each environment gets its own Serilog settings
            Log.Logger = new LoggerConfiguration()
                .ReadFrom.Configuration(builder.Configuration)
                .CreateLogger();
            builder.Host.UseSerilog();

            try
            {
                Log.Information("Starting application in {Environment}", builder.Environment.EnvironmentName);

                // Configure Services
                ConfigureServices(builder);

                // Build Application
                var app = builder.Build();

                // Configure Middleware
                ConfigureMiddleware(app);

                await app.RunAsync();
            }
            catch (Exception ex) when (ex is not HostAbortedException)
            {
                // Without this a startup crash never reaches the log file
                Log.Fatal(ex, "Application terminated unexpectedly");
                throw;
            }
            finally
            {
                await Log.CloseAndFlushAsync();
            }
        }

        private static void ConfigureServices(WebApplicationBuilder builder)
        {
            var applicationAssembly = typeof(Application.AssemblyReference).Assembly;
            //builder.Services.AddCors(options =>
            //{
            //    options.AddPolicy("SwaggerCors",
            //        builder =>
            //        {
            //            builder
            //                .AllowAnyOrigin()
            //                .AllowAnyHeader()
            //                .AllowAnyMethod();
            //        });
            //});

            builder.Services.AddCors(options =>
            {
                options.AddPolicy("SignalRCors", policy =>
                {
                    policy.SetIsOriginAllowed(origin => true) // Allow any origin since it is mobile app API
                          .AllowAnyHeader()
                          .AllowAnyMethod()
                          .AllowCredentials(); // This is crucial for SignalR
                });
            });

            //Add Controllers
            builder.Services.AddControllers()
                .AddJsonOptions(options =>
                {
                    options.JsonSerializerOptions.Converters.Add(new TrimmingJsonConverter());
                    options.JsonSerializerOptions.Converters.Add(new JsonConverterForUtcDateTime());
                    options.JsonSerializerOptions.Converters.Add(new TimeOnlyJsonConverter());
                    options.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());

                    // Polymorphic bodies (notebook entries) carry a "type" discriminator. Without this, STJ only
                    // finds it as the object's first key — a client's key order shouldn't decide whether a request parses.
                    options.JsonSerializerOptions.AllowOutOfOrderMetadataProperties = true;
                    // ...and a body without one is a 400, not a 500.
                    options.JsonSerializerOptions.TypeInfoResolver =
                        (options.JsonSerializerOptions.TypeInfoResolver ?? new DefaultJsonTypeInfoResolver())
                        .WithAddedModifier(Application.Common.Json.PolymorphicJsonModifiers.RequireDiscriminatorOnAbstractTypes);
                });

            // Add Swagger for API Documentation
            builder.Services.AddEndpointsApiExplorer();
            builder.Services.AddSwaggerGen(options =>
            {
                options.UseAllOfToExtendReferenceSchemas();
                options.SchemaFilter<NonNullableStringsSchemaFilter>();
                // [JsonDerivedType] types (notebook entry bodies, public profiles) render as oneOf, instead of an empty
                // base object that claims no properties are allowed. Driven by the STJ attributes, not C# inheritance.
                options.UseOneOfForPolymorphism();
                options.SelectSubTypesUsing(SwaggerJsonPolymorphism.SubTypes);
                options.SelectDiscriminatorNameUsing(SwaggerJsonPolymorphism.DiscriminatorName);
                options.SelectDiscriminatorValueUsing(SwaggerJsonPolymorphism.DiscriminatorValue);
                options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
                {
                    In = ParameterLocation.Header,
                    Description = "Please enter ONLY token",
                    Name = "Authorization",
                    Type = SecuritySchemeType.Http,
                    BearerFormat = "JWT",
                    Scheme = "Bearer"
                });
                options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference("Bearer", document)] = []
                });

                options.AddSecurityDefinition("x-time-zone", new OpenApiSecurityScheme
                {
                    In = ParameterLocation.Header,
                    Name = "x-time-zone",
                    Type = SecuritySchemeType.ApiKey,
                    Description = "Specify the user's timezone in IANA format (e.g., 'America/New_York')"
                });

                options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference("x-time-zone", document)] = []
                });
            });

            // Register Repositories
            builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();

            // Register Services
            builder.Services.AddSingleton<ITokenGenerator, TokenGenerator>();
            builder.Services.AddSingleton<ITokenValidator, TokenValidator>();
            builder.Services.AddSingleton<ILevelCalculator, LevelCalculator>();
            builder.Services.AddSingleton<IClock>(SystemClock.Instance); // Use NodaTime's SystemClock
            builder.Services.AddScoped<INicknameGenerator, NicknameGenerator>();
            builder.Services.AddScoped<IQuestMapper, QuestMapper>();
            builder.Services.AddScoped<IUserMaintenanceService, UserMaintenanceService>();
            builder.Services.AddScoped<IEmailSender, EmailSender>();
            builder.Services.AddScoped<IForgotPasswordEmailSender, ForgotPasswordEmailSender>();
            builder.Services.AddScoped<IPhotoService, CloudinaryPhotoService>();
            builder.Services.AddScoped<IUrlBuilder, CloudinaryUrlBuilder>();
            builder.Services.AddSingleton<INotificationSender, SignalRNotificationSender>();
            builder.Services.AddScoped<INotificationService, NotificationService>();

            // Register Badge awarding strategies
            // Orchestrator
            builder.Services.AddScoped<IBadgeAwardingService, BadgeAwardingService>();
            // Strategies
            builder.Services.AddScoped<IBadgeAwardingStrategy, BalancedHeroBadgeStrategy>();
            builder.Services.AddScoped<IBadgeAwardingStrategy, Complete500QuestsBadgeStrategy>();
            builder.Services.AddScoped<IBadgeAwardingStrategy, CompleteDailySevenBadgeStrategy>();
            builder.Services.AddScoped<IBadgeAwardingStrategy, CompleteDailyThirtyBadgeStrategy>();
            builder.Services.AddScoped<IBadgeAwardingStrategy, CompleteMonthlyTwelveBadgeStrategy>();
            builder.Services.AddScoped<IBadgeAwardingStrategy, Create100QuestsBadgeStrategy>();
            builder.Services.AddScoped<IBadgeAwardingStrategy, CreateFirstQuestBadgeStrategy>();
            builder.Services.AddScoped<IBadgeAwardingStrategy, CreateTwentyQuestsBadgeStrategy>();
            builder.Services.AddScoped<IBadgeAwardingStrategy, FailureComebackBadgeStrategy>();
            builder.Services.AddScoped<IBadgeAwardingStrategy, GoalCompleteFiftyBadgeStrategy>();
            builder.Services.AddScoped<IBadgeAwardingStrategy, GoalCompleteFirstBadgeStrategy>();
            builder.Services.AddScoped<IBadgeAwardingStrategy, GoalCompleteTenBadgeStrategy>();
            builder.Services.AddScoped<IBadgeAwardingStrategy, GoalCompleteYearlyBadgeStrategy>();
            builder.Services.AddScoped<IBadgeAwardingStrategy, GoalCreateFirstBadgeStrategy>();
            builder.Services.AddScoped<IBadgeAwardingStrategy, GoalCreateTenBadgeStrategy>();
            builder.Services.AddScoped<IBadgeAwardingStrategy, StreakRecoveryBadgeStrategy>();

            // Register Update Friend Invitation Status strategies
            builder.Services.AddScoped<IInvitationStatusUpdateStrategy, AcceptInvitationStrategy>();
            builder.Services.AddScoped<IInvitationStatusUpdateStrategy, RejectInvitationStrategy>();
            builder.Services.AddScoped<IInvitationStatusUpdateStrategy, CancelInvitationStrategy>();

            // Register Validators
            builder.Services.AddValidatorsFromAssemblyContaining<RegisterCommandValidator>();

            // Register Mapster
            var typeAdapterConfig = new TypeAdapterConfig();

            typeAdapterConfig.Scan(applicationAssembly); // Scan the current assembly for mappings

            builder.Services.AddSingleton(typeAdapterConfig);

            builder.Services.AddScoped<IMapper, ServiceMapper>();

            // Register MediatR
            builder.Services.AddMediatR(cfg =>
            {
                cfg.LicenseKey = builder.Configuration["AutomapperKey"] ?? string.Empty;
                cfg.RegisterServicesFromAssembly(applicationAssembly);
                cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
            });

            // Register SignalR
            builder.Services.AddSignalR();
            // Custom provider as we don't use 'sub' claim
            builder.Services.AddSingleton<IUserIdProvider, UserProfileIdProvider>();

            // Configure EF Core with SQL Server
            builder.Services.AddDbContext<AppDbContext>(options =>
            {
                options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"));
                options.EnableSensitiveDataLogging(builder.Environment.IsDevelopment()); // Enable sensitive data logging only in development
            });

            // Register Password Hasher
            builder.Services.AddScoped<IPasswordHasher<Account>, PasswordHasher<Account>>();
            builder.Services.Configure<PasswordHasherOptions>(options =>
            {
                options.CompatibilityMode = PasswordHasherCompatibilityMode.IdentityV3;
                options.IterationCount = 100000;
            });

            // Register configurations
            builder.Services.Configure<JwtSettings>(builder.Configuration.GetSection(JwtSettings.SectionName));
            builder.Services.Configure<LevelingOptions>(builder.Configuration.GetSection(LevelingOptions.SectionName));
            builder.Services.Configure<EmailSettings>(builder.Configuration.GetSection(EmailSettings.SectionName));
            builder.Services.Configure<CloudinarySettings>(builder.Configuration.GetSection(CloudinarySettings.SectionName));

            // Configure Cloudinary settings
            builder.Services.AddSingleton(sp =>
            {
                var settings = sp.GetRequiredService<IOptions<CloudinarySettings>>().Value;

                var account = new CloudinaryDotNet.Account(
                    settings.CloudName,
                    settings.ApiKey,
                    settings.ApiSecret);

                var cloudinary = new CloudinaryDotNet.Cloudinary(account)
                {
                    Api = { Secure = true }
                };

                return cloudinary;
            });

            // Configure Authentication
            builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme) // Default is not necessary since we use only one scheme
                .AddJwtBearer(options =>
                {
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = false,
                        ValidateAudience = false,
                        ValidateLifetime = true,
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(builder.Configuration["Jwt:AccessToken:Key"]!)),
                        ClockSkew = TimeSpan.FromSeconds(30) // 30s tolerance for the expiration date
                    };

                    options.Events = new JwtBearerEvents
                    {
                        OnMessageReceived = context =>
                        {
                            var logger = context.HttpContext.RequestServices.GetRequiredService<ILogger<Program>>();

                            var accessToken = context.Request.Query["access_token"];
                            var path = context.HttpContext.Request.Path;

                            if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/api/hubs/notifications"))
                            {
                                context.Token = accessToken;
                            }

                            return Task.CompletedTask;
                        }
                    };
                });

            builder.Services.AddAuthorization();

            // Register Token Handler
            builder.Services.AddSingleton<JwtSecurityTokenHandler>();

            // Register Startup Tasks
            // One pass replaces the quest reset, occurrence generation, statistics and goal-expiry tasks.
            // It is a safety net: correctness comes from IUserMaintenanceService on the read path, because
            // this app pool shuts down after fifteen idle minutes and cannot be relied on to tick.
            builder.Services.AddHostedService<RunMaintenanceTask>();
            builder.Services.AddHostedService<GenerateRecurringTransactionsTask>();
        }

        private static void ConfigureMiddleware(WebApplication app)
        {
            app.UseMiddleware<ExceptionHandlingMiddleware>();

            app.UseHttpsRedirection();
            //app.UseCors("SwaggerCors");
            app.UseCors("SignalRCors");
            app.UseRouting();

            app.UseAuthentication();
            app.UseAuthorization();

            app.MapHub<NotificationHub>("/api/hubs/notifications");

            app.MapControllers();

            app.UseSwagger();
            app.UseSwaggerUI(options =>
            {
                options.SwaggerEndpoint("/swagger/v1/swagger.json", "GoodieHabits API V1");
                options.RoutePrefix = string.Empty; // Set to empty to make Swagger at root
            });
        }
    }
}
