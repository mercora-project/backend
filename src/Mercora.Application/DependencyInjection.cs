using FluentValidation;
using Mercora.Application.Users.LoginUser;
using Mercora.Application.Users.RegisterUser;
using Microsoft.Extensions.DependencyInjection;

namespace Mercora.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssemblyContaining<RegisterUserValidator>();
        services.AddScoped<RegisterUserHandler>();
        services.AddScoped<LoginUserHandler>();

        return services;
    }
}
