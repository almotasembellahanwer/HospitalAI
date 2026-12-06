namespace HospitalAI.Modules.Identity.Application;

public interface IPasswordHasher
{
    string Hash(string password);
}
