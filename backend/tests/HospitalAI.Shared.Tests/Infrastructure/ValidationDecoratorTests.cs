using FluentValidation;
using HospitalAI.Shared.Infrastructure.Cqrs;
using HospitalAI.Shared.Kernel;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalAI.Shared.Tests.Infrastructure;

// xUnit creates a new instance per test, so each test gets a fresh container and call log.
public sealed class ValidationDecoratorTests : IDisposable
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private readonly CallLog _calls = new();
    private readonly ServiceProvider _root;

    public ValidationDecoratorTests()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_calls);
        services.AddCqrsHandlers(typeof(ValidationDecoratorTests).Assembly);
        services.AddCqrsValidation();
        _root = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    public void Dispose() => _root.Dispose();

    [Fact]
    public async Task Invalid_command_returns_validation_error_without_calling_the_handler()
    {
        using var scope = CreateRequestScope();
        var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<CreatePatient, Guid>>();

        var result = await handler.Handle(new CreatePatient(""), Ct);

        Assert.Equal(ErrorType.Validation, result.Error!.Type);
        Assert.Contains("Name", result.Error.ValidationErrors!.Keys);
        Assert.Empty(_calls.Handled);
    }

    [Fact]
    public async Task Valid_command_reaches_the_handler()
    {
        using var scope = CreateRequestScope();
        var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<CreatePatient, Guid>>();

        var result = await handler.Handle(new CreatePatient("Layla"), Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal([nameof(CreatePatient)], _calls.Handled);
    }

    [Fact]
    public async Task Invalid_command_without_result_returns_validation_error()
    {
        using var scope = CreateRequestScope();
        var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<ArchivePatient>>();

        var result = await handler.Handle(new ArchivePatient(Guid.Empty), Ct);

        Assert.Equal(ErrorType.Validation, result.Error!.Type);
        Assert.Empty(_calls.Handled);
    }

    [Fact]
    public async Task Invalid_query_returns_validation_error()
    {
        using var scope = CreateRequestScope();
        var handler = scope.ServiceProvider.GetRequiredService<IQueryHandler<SearchPatients, string[]>>();

        var result = await handler.Handle(new SearchPatients(Page: 0), Ct);

        Assert.Equal(ErrorType.Validation, result.Error!.Type);
        Assert.Empty(_calls.Handled);
    }

    [Fact]
    public async Task Request_without_a_validator_passes_through()
    {
        using var scope = CreateRequestScope();
        var handler = scope.ServiceProvider.GetRequiredService<IQueryHandler<GetPatientCount, int>>();

        var result = await handler.Handle(new GetPatientCount(), Ct);

        Assert.Equal(3, result.Value);
        Assert.Equal([nameof(GetPatientCount)], _calls.Handled);
    }

    // Handlers are scoped, so resolve them the way ASP.NET Core does: one scope per request.
    private IServiceScope CreateRequestScope() => _root.CreateScope();
}

// ---- Test doubles: internal on purpose, the same visibility module handlers will use ----

internal sealed class CallLog
{
    public List<string> Handled { get; } = [];
}

public sealed record CreatePatient(string Name) : ICommand<Guid>;

internal sealed class CreatePatientValidator : AbstractValidator<CreatePatient>
{
    public CreatePatientValidator() => RuleFor(x => x.Name).NotEmpty();
}

internal sealed class CreatePatientHandler(CallLog calls) : ICommandHandler<CreatePatient, Guid>
{
    public Task<Result<Guid>> Handle(CreatePatient command, CancellationToken cancellationToken)
    {
        calls.Handled.Add(nameof(CreatePatient));
        return Task.FromResult<Result<Guid>>(Guid.CreateVersion7());
    }
}

public sealed record ArchivePatient(Guid PatientId) : ICommand;

internal sealed class ArchivePatientValidator : AbstractValidator<ArchivePatient>
{
    public ArchivePatientValidator() => RuleFor(x => x.PatientId).NotEmpty();
}

internal sealed class ArchivePatientHandler(CallLog calls) : ICommandHandler<ArchivePatient>
{
    public Task<Result> Handle(ArchivePatient command, CancellationToken cancellationToken)
    {
        calls.Handled.Add(nameof(ArchivePatient));
        return Task.FromResult(Result.Success());
    }
}

public sealed record SearchPatients(int Page) : IQuery<string[]>;

internal sealed class SearchPatientsValidator : AbstractValidator<SearchPatients>
{
    public SearchPatientsValidator() => RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
}

internal sealed class SearchPatientsHandler(CallLog calls) : IQueryHandler<SearchPatients, string[]>
{
    public Task<Result<string[]>> Handle(SearchPatients query, CancellationToken cancellationToken)
    {
        calls.Handled.Add(nameof(SearchPatients));
        return Task.FromResult<Result<string[]>>(Array.Empty<string>());
    }
}

public sealed record GetPatientCount : IQuery<int>;

internal sealed class GetPatientCountHandler(CallLog calls) : IQueryHandler<GetPatientCount, int>
{
    public Task<Result<int>> Handle(GetPatientCount query, CancellationToken cancellationToken)
    {
        calls.Handled.Add(nameof(GetPatientCount));
        return Task.FromResult<Result<int>>(3);
    }
}
