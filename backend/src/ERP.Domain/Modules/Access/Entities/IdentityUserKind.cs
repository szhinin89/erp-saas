namespace ERP.Domain.Access.Entities;

/// <summary>
/// ZH-PLATFORM-F5-B1 — tipo de identidad. <see cref="Human"/> es el valor de todas las identidades
/// existentes y conserva su comportamiento. <see cref="Service"/> es una identidad operativa no
/// interactiva (ADR-058, F5-D13): sin contraseña utilizable, sin sesiones ni tokens humanos, sin roles
/// globales y fuera de la administración IAM ordinaria. El tipo es inmutable: ninguna operación convierte
/// una identidad de servicio en humana ni al revés.
/// </summary>
public enum IdentityUserKind
{
    Human = 0,
    Service = 1,
}
