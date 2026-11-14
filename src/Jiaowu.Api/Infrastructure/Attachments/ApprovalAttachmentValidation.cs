using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Infrastructure.Attachments;

public enum AttachmentValidationError { None, InvalidName, EmptyFile, FileTooLarge, TooManyFiles, ExtensionNotAllowed }

public static class ApprovalAttachmentValidation
{
    public static AttachmentValidationError Validate(ApprovalAttachmentPolicy policy, string fileName, long length, int existingCount)
    {
        if (string.IsNullOrWhiteSpace(fileName) || fileName.Length > 255 || fileName is "." or ".." ||
            fileName.IndexOfAny(['/', '\\']) >= 0 || fileName.Any(char.IsControl))
            return AttachmentValidationError.InvalidName;
        if (length <= 0) return AttachmentValidationError.EmptyFile;
        if (length > policy.MaxFileBytes) return AttachmentValidationError.FileTooLarge;
        if (existingCount >= policy.MaxFileCount) return AttachmentValidationError.TooManyFiles;
        var extension = Path.GetExtension(fileName);
        if (!policy.AllowedExtensions.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Contains(extension, StringComparer.OrdinalIgnoreCase))
            return AttachmentValidationError.ExtensionNotAllowed;
        return AttachmentValidationError.None;
    }
}
