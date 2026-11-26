using FluentValidation;
using GroupGame.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GroupGame.Application.Features.Users;

/// <summary>Валидаторы профиля; обработчики команд/запросов регистрируются через CqrsModule.</summary>
public sealed class UsersModule : IDependencyModule
{
    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<IValidator<UpdateProfileCommand>, UpdateProfileCommandValidator>();
        services.AddScoped<IValidator<UpdateSportsCommand>, UpdateSportsCommandValidator>();
    }
}
