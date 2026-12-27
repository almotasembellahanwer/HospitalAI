using HospitalAI.Modules.Clinical.Domain;
using HospitalAI.Modules.Clinical.Infrastructure;
using HospitalAI.Modules.Identity.Infrastructure;
using HospitalAI.Modules.Patients.Application;
using HospitalAI.Modules.Patients.Domain;
using HospitalAI.Modules.Patients.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace HospitalAI.Host.Seeding;

/// <summary>
/// Synthetic patients with signed visits, for trying the AI features. Runs only in Development with
/// Seed:DemoData=true, and only while there are no patients.
/// </summary>
internal static class DemoDataSeeder
{
    private const string DoctorEmail = "doctor@hospital.local";

    private static readonly DemoPatient[] Patients =
    [
        new("Omar", "Khalil", new DateOnly(1961, 4, 12), Sex.Male, ["Penicillin"], ["Hypertension", "Type 2 diabetes"],
        [
            new(210, "Follow-up for blood pressure.", "BP 158/94, HbA1c 8.4%.", "Uncontrolled hypertension and type 2 diabetes.", "Start amlodipine 5 mg daily. Continue metformin 1 g twice daily."),
            new(120, "Feels well, no dizziness.", "BP 142/86, HbA1c 7.8%.", "Both conditions improving.", "Increase amlodipine to 10 mg daily. Repeat HbA1c in 3 months."),
            new(30, "Mild ankle swelling since the dose increase.", "BP 132/80, trace ankle oedema.", "Hypertension controlled. Oedema likely from amlodipine.", "Reduce amlodipine to 5 mg, add losartan 50 mg daily. Check potassium in 2 weeks."),
        ]),
        new("ليلى", "حداد", new DateOnly(1994, 9, 3), Sex.Female, ["الأسبرين"], ["الربو"],
        [
            new(160, "صفير وضيق تنفس ليلي مرتين أسبوعيا.", "صفير زفيري خفيف، الأكسجين 97%.", "ربو غير مضبوط جيدا.", "بدء بوديزونيد استنشاقي مرتين يوميا وسالبوتامول عند الحاجة."),
            new(90, "تحسن الأعراض، استيقاظ ليلي مرة في الشهر.", "الصدر صاف، الأكسجين 98%.", "الربو مضبوط جزئيا.", "الاستمرار على العلاج ومراجعة طريقة استخدام البخاخ."),
            new(20, "لا أعراض ليلية.", "الصدر صاف، الأكسجين 99%.", "الربو مضبوط.", "الاستمرار على الجرعة نفسها والمراجعة بعد 3 أشهر."),
        ]),
        new("Mary", "Collins", new DateOnly(1978, 1, 27), Sex.Female, [], ["Knee osteoarthritis"],
        [
            new(200, "Right knee pain on stairs for 6 months.", "Crepitus, no effusion, full extension.", "Right knee osteoarthritis.", "Physiotherapy referral, topical diclofenac."),
            new(110, "Pain improved with exercises.", "Better quadriceps strength.", "Osteoarthritis, improving.", "Continue home exercises. Weight loss advice given."),
            new(45, "Pain returned after a long walk.", "Mild effusion of the right knee.", "Osteoarthritis flare.", "Relative rest, paracetamol as needed, review in 6 weeks."),
        ]),
        new("Yusuf", "Nasser", new DateOnly(2001, 11, 8), Sex.Male, [], [], []),
    ];

    public static async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var patients = scope.ServiceProvider.GetRequiredService<PatientsDbContext>();
        if (await patients.Patients.AnyAsync(cancellationToken))
        {
            return;
        }

        var doctorId = await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Users
            .Where(u => u.Email == DoctorEmail)
            .Select(u => u.Id)
            .SingleAsync(cancellationToken);
        var mrns = scope.ServiceProvider.GetRequiredService<IPatientRepository>();
        var clinical = scope.ServiceProvider.GetRequiredService<ClinicalDbContext>();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();

        foreach (var demo in Patients)
        {
            var patient = Patient.Create(
                await mrns.NextMrnNumberAsync(cancellationToken),
                demo.FirstName,
                demo.LastName,
                demo.DateOfBirth,
                demo.Sex,
                phone: null,
                demo.Allergies,
                demo.ChronicConditions,
                now);
            patients.Add(patient);

            foreach (var demoVisit in demo.Visits)
            {
                var at = now.AddDays(-demoVisit.DaysAgo);
                var visit = VisitNote.Create(patient.Id, doctorId, demoVisit.Subjective, at);
                visit.Update(
                    demoVisit.Subjective,
                    new SoapText(demoVisit.Subjective, demoVisit.Objective, demoVisit.Assessment, demoVisit.Plan),
                    aiModel: null);
                visit.Sign(at);
                clinical.Add(visit);
            }
        }

        // Visits first: if this stops halfway, there are still no patients and the next start seeds again.
        await clinical.SaveChangesAsync(cancellationToken);
        await patients.SaveChangesAsync(cancellationToken);
    }

    private sealed record DemoPatient(
        string FirstName, string LastName, DateOnly DateOfBirth, Sex Sex,
        string[] Allergies, string[] ChronicConditions, DemoVisit[] Visits);

    private sealed record DemoVisit(int DaysAgo, string Subjective, string Objective, string Assessment, string Plan);
}
