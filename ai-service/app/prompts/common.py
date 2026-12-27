from app.schemas import Patient

LANGUAGE_NAMES = {"en": "English", "ar": "Arabic"}


def _join(items: list[str]) -> str:
    return ", ".join(items) if items else "none recorded"


def patient_context(patient: Patient) -> str:
    return (
        "Patient context:\n"
        f"- Age: {patient.age_years} years\n"
        f"- Sex: {patient.sex}\n"
        f"- Allergies: {_join(patient.allergies)}\n"
        f"- Chronic conditions: {_join(patient.chronic_conditions)}"
    )
