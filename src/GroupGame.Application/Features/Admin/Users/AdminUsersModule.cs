using FluentValidation;
using GroupGame.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GroupGame.Application.Features.Admin.Users;

public sealed class AdminUsersModule : IDependencyModule
{
    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<AdminUserService>();

        services.AddScoped<IValidator<ChangeUserStatusRequest>, ChangeUserStatusRequestValidator>();
        services.AddScoped<IValidator<ChangeUserRolesRequest>, ChangeUserRolesRequestValidator>();
    }
}
