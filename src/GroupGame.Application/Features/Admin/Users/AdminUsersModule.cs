using FluentValidation;
using GroupGame.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GroupGame.Application.Features.Admin.Users;

/// <summary>Валидаторы админ-действий; обработчики регистрируются через CqrsModule.</summary>
public sealed class AdminUsersModule : IDependencyModule
{
    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<IValidator<ChangeUserStatusCommand>, ChangeUserStatusCommandValidator>();
        services.AddScoped<IValidator<ChangeUserRolesCommand>, ChangeUserRolesCommandValidator>();
    }
}
