using FluentValidation;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Patients.Application;

public sealed record SearchPatientsQuery(string? Search, int Page) : IQuery<PatientPageDto>;

public sealed record PatientPageDto(IReadOnlyList<PatientListItemDto> Items, int Page, int PageSize, int Total);

public sealed record PatientListItemDto(
    Guid Id, string Mrn, string FirstName, string LastName, DateOnly DateOfBirth, string Sex);

internal sealed class SearchPatientsQueryValidator : AbstractValidator<SearchPatientsQuery>
{
    private const int SearchMaxLength = 100;
    private const int MaxPage = 1_000_000;

    public SearchPatientsQueryValidator()
    {
        RuleFor(q => q.Search).MaximumLength(SearchMaxLength);
        RuleFor(q => q.Page).InclusiveBetween(1, MaxPage);
    }
}

internal sealed class SearchPatientsQueryHandler(IPatientReadModel patients) : IQueryHandler<SearchPatientsQuery, PatientPageDto>
{
    private const int PageSize = 20;

    public async Task<Result<PatientPageDto>> Handle(SearchPatientsQuery query, CancellationToken cancellationToken)
    {
        var (items, total) = await patients.SearchAsync(
            query.Search?.Trim() ?? string.Empty, (query.Page - 1) * PageSize, PageSize, cancellationToken);
        return new PatientPageDto(items, query.Page, PageSize, total);
    }
}
