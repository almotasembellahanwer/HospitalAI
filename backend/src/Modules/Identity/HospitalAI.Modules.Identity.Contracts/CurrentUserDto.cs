namespace HospitalAI.Modules.Identity.Contracts;

public sealed record CurrentUserDto(Guid Id, string Email, string FullName, string Role, string PreferredLanguage);
