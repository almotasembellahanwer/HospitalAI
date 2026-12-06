using System.Text.RegularExpressions;
using FluentValidation;
using HospitalAI.Modules.Patients.Domain;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Patients.Application;

public sealed record CreatePatientCommand(
    string? FirstName,
    string? LastName,
    DateOnly? DateOfBirth,
    string? Sex,
    string? Phone,
    IReadOnlyList<string?>? Allergies,
    IReadOnlyList<string?>? ChronicConditions) : ICommand<Guid>;

internal sealed class CreatePatientCommandValidator : AbstractValidator<CreatePatientCommand>
{
    private const string PhonePattern = @"^[0-9+\- ]+$";

    public CreatePatientCommandValidator(TimeProvider time)
    {
        RuleFor(c => c.FirstName)
            .Must(NotBlank).WithMessage("'First Name' must not be empty.")
            .Must(WithinNameLength).WithMessage($"'First Name' must be at most {Patient.NameMaxLength} characters.");
        RuleFor(c => c.LastName)
            .Must(NotBlank).WithMessage("'Last Name' must not be empty.")
            .Must(WithinNameLength).WithMessage($"'Last Name' must be at most {Patient.NameMaxLength} characters.");

        RuleFor(c => c.DateOfBirth)
            .NotNull()
            .Must(dob => dob is null || dob.Value <= Today(time))
            .WithMessage("'Date Of Birth' must not be in the future.")
            .Must(dob => dob is null || dob.Value >= Today(time).AddYears(-Patient.MaxAgeYears))
            .WithMessage($"'Date Of Birth' must be at most {Patient.MaxAgeYears} years ago.");

        RuleFor(c => c.Sex)
            .Must(sex => sex is nameof(Sex.Male) or nameof(Sex.Female))
            .WithMessage("'Sex' must be Male or Female.");

        RuleFor(c => c.Phone)
            .Must(phone => string.IsNullOrWhiteSpace(phone) || phone.Trim().Length is >= Patient.PhoneMinLength and <= Patient.PhoneMaxLength)
            .WithMessage($"'Phone' must be {Patient.PhoneMinLength} to {Patient.PhoneMaxLength} characters.")
            .Must(phone => string.IsNullOrWhiteSpace(phone) || Regex.IsMatch(phone.Trim(), PhonePattern))
            .WithMessage("'Phone' may contain only digits, +, spaces and dashes.");

        RuleFor(c => c.Allergies).Must(HaveAtMostMaxItems).WithMessage($"'Allergies' must have at most {Patient.ListMaxCount} items.");
        RuleForEach(c => c.Allergies)
            .Must(NotBlank).WithMessage("'Allergies' items must not be empty.")
            .Must(WithinItemLength).WithMessage($"'Allergies' items must be at most {Patient.ListItemMaxLength} characters.");

        RuleFor(c => c.ChronicConditions).Must(HaveAtMostMaxItems).WithMessage($"'Chronic Conditions' must have at most {Patient.ListMaxCount} items.");
        RuleForEach(c => c.ChronicConditions)
            .Must(NotBlank).WithMessage("'Chronic Conditions' items must not be empty.")
            .Must(WithinItemLength).WithMessage($"'Chronic Conditions' items must be at most {Patient.ListItemMaxLength} characters.");
    }

    private static bool NotBlank(string? value) => !string.IsNullOrWhiteSpace(value);

    private static bool WithinNameLength(string? value) => value is null || value.Trim().Length <= Patient.NameMaxLength;

    private static bool WithinItemLength(string? value) => value is null || value.Trim().Length <= Patient.ListItemMaxLength;

    private static DateOnly Today(TimeProvider time) => DateOnly.FromDateTime(time.GetLocalNow().DateTime);

    private static bool HaveAtMostMaxItems(IReadOnlyList<string?>? items) => items is null || items.Count <= Patient.ListMaxCount;
}

internal sealed class CreatePatientCommandHandler(IPatientRepository patients, TimeProvider time)
    : ICommandHandler<CreatePatientCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreatePatientCommand command, CancellationToken cancellationToken)
    {
        var phone = command.Phone?.Trim();
        var patient = Patient.Create(
            await patients.NextMrnNumberAsync(cancellationToken),
            command.FirstName!.Trim(),
            command.LastName!.Trim(),
            command.DateOfBirth!.Value,
            Enum.Parse<Sex>(command.Sex!),
            string.IsNullOrEmpty(phone) ? null : phone,
            Normalize(command.Allergies),
            Normalize(command.ChronicConditions),
            time.GetUtcNow());

        patients.Add(patient);
        await patients.SaveChangesAsync(cancellationToken);
        return patient.Id;
    }

    private static IEnumerable<string> Normalize(IReadOnlyList<string?>? items) =>
        (items ?? []).Select(item => item!.Trim());
}
