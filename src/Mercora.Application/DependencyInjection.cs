using FluentValidation;
using Mercora.Application.Users.LoginUser;
using Mercora.Application.Users.RegisterUser;
using Mercora.Application.Users.ResetPassword;
using Microsoft.Extensions.DependencyInjection;

namespace Mercora.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssemblyContaining<RegisterUserValidator>();
        services.AddScoped<RegisterUserHandler>();
        services.AddScoped<LoginUserHandler>();
        services.AddScoped<ResetPasswordHandler>();

        return services;
    }
}
