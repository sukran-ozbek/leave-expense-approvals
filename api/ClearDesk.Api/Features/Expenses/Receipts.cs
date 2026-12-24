using System.Security.Claims;
using System.Security.Cryptography;
using ClearDesk.Api.Data;
using ClearDesk.Api.Domain;
using ClearDesk.Api.Features.Approvals;
using ClearDesk.Api.Features.Auth;
using ClearDesk.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ClearDesk.Api.Features.Expenses;

public sealed record ReceiptDto(Guid Id, string FileName, string ContentType, long SizeBytes);

public static class ReceiptFiles
{
    public const long MaxBytes = 5 * 1024 * 1024;

    /// <summary>
    /// The type comes from the file's first bytes, not from its name or the browser's Content-Type,
    /// so an HTML file renamed to receipt.pdf is refused.
    /// </summary>
    public static string? DetectContentType(ReadOnlySpan<byte> head)
    {
        if (head.StartsWith("%PDF-"u8))
        {
            return "application/pdf";
        }
        if (head.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            return "image/png";
        }
        if (head.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }))
        {
            return "image/jpeg";
        }
        return null;
    }

    public static string SafeFileName(string? name, string contentType)
    {
        var baseName = Path.GetFileNameWithoutExtension(name ?? "");
        var cleaned = new string(baseName.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_' or ' ').ToArray()).Trim();
        if (cleaned.Length == 0)
        {
            cleaned = "receipt";
        }
        if (cleaned.Length > 80)
        {
            cleaned = cleaned[..80];
        }
        var ext = contentType switch
        {
            "application/pdf" => ".pdf",
            "image/png" => ".png",
            _ => ".jpg",
        };
        return cleaned + ext;
    }

    public static void MapReceiptEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/receipts").WithTags("Expenses").RequireAuthorization();

        group.MapPost("/", async (IFormFile file, ClaimsPrincipal user, AppDbContext db, IClock clock, CancellationToken ct) =>
        {
            var actor = await db.RequireActorAsync(user, ct);
            if (file.Length == 0)
            {
                throw AppException.BadRequest("empty_file", "The file is empty.");
            }
            if (file.Length > MaxBytes)
            {
                throw AppException.BadRequest("too_large", "Receipts can be up to 5 MB. Try a smaller photo or a PDF.");
            }

            using var ms = new MemoryStream();
            await file.CopyToAsync(ms, ct);
            var bytes = ms.ToArray();
            var type = DetectContentType(bytes.AsSpan(0, Math.Min(bytes.Length, 16)))
                ?? throw AppException.BadRequest("unsupported_type", "Please upload a PDF, JPG or PNG.");

            var receipt = new ReceiptFile
            {
                UploadedById = actor.Id,
                FileName = SafeFileName(file.FileName, type),
                ContentType = type,
                SizeBytes = bytes.Length,
                Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)),
                Content = bytes,
                UploadedAtUtc = clock.UtcNow,
            };
            db.Receipts.Add(receipt);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/receipts/{receipt.Id}", new ReceiptDto(receipt.Id, receipt.FileName, receipt.ContentType, receipt.SizeBytes));
        })
        .DisableAntiforgery() // JWT in a header, not a cookie: there's no cross-site form to forge.
        .Produces<ReceiptDto>(StatusCodes.Status201Created);

        group.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            var actor = await db.RequireActorAsync(user, ct);
            var receipt = await db.Receipts.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct)
                ?? throw AppException.NotFound("The receipt");

            if (receipt.UploadedById != actor.Id)
            {
                // Anyone else needs to be allowed to see a claim that uses this receipt.
                var claimants = await db.ExpenseItems.AsNoTracking()
                    .Where(i => i.ReceiptId == id)
                    .Join(db.ExpenseClaims, i => i.ClaimId, c => c.Id, (i, c) => c.EmployeeId)
                    .Join(db.Employees, eid => eid, e => e.Id, (eid, e) => e)
                    .ToListAsync(ct);
                if (!claimants.Any(c => ApprovalRules.CanViewExpense(actor, c)))
                {
                    throw AppException.NotFound("The receipt");
                }
            }

            return Results.File(receipt.Content, receipt.ContentType, receipt.FileName);
        });
    }
}
