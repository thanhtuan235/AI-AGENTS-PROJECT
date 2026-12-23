namespace EOffice.Mock.DTOs
{
    public record EOfficeDocumentDto(
        int DocumentId,
        string DocumentCode,
        string Title,
        string DocumentType,
        string Category,
        string Version,
        DateTime EffectiveDate,
        DateTime? ExpiryDate,
        string IssuingDepartment,
        string AccessLevel,
        List<string> AllowedRoles,
        List<string> AllowedDepartments,
        string FileName,
        string FileUrl
    );
}