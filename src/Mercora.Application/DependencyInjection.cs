using FluentValidation;
using Mercora.Application.Users.ForgotPassword;
using Mercora.Application.Users.GetCurrentUser;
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
        services.AddScoped<ForgotPasswordHandler>();
        services.AddScoped<GetCurrentUserHandler>();
        services.AddScoped<Billing.ClaimCreditPackageHandler>();
        services.AddScoped<Catalog.IngestStoreListing.IngestStoreListingHandler>();
        services.AddScoped<Catalog.ResolveListingMatch.ResolveListingMatchHandler>();
        services.AddScoped<Catalog.GetCanonicalProduct.GetCanonicalProductByIdHandler>();
        services.AddScoped<Catalog.SearchProducts.SearchProductsHandler>();
        services.AddScoped<Catalog.GetProductPriceHistory.GetProductPriceHistoryHandler>();

        return services;
    }
}
