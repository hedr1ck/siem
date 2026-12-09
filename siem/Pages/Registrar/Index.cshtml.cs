using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;
using siem.Data;

namespace siem.Pages.Registrar;

[Authorize(Policy = "RegistrarOrAdmin")]
public class IndexModel : PageModel
{
    private readonly DatabaseHelper _db;

    public IndexModel(DatabaseHelper db)
    {
        _db = db;
    }

    public string CurrentTermLabel { get; private set; } = "No Active Term Set";
    public int ActiveProgramsCount { get; private set; }
    public int ActiveCurriculaCount { get; private set; }
    public int OpenOfferingsCount { get; private set; }
    public int PendingEnrollmentsCount { get; private set; }
    public int SubmittedGradesCount { get; private set; }
    public List<PendingEnrollmentSummary> PendingEnrollments { get; private set; } = new();

    public async Task OnGetAsync()
    {
        await using var conn = await _db.OpenConnectionAsync();

        await using (var termCmd = new MySqlCommand(
            "SELECT CONCAT(school_year, ' - ', semester, ' (', status, ')') FROM academic_terms WHERE is_current = 1 LIMIT 1;",
            conn))
        {
            var result = await termCmd.ExecuteScalarAsync();
            if (result != null && result != DBNull.Value)
            {
                CurrentTermLabel = result.ToString()!;
            }
        }

        ActiveProgramsCount = await ExecuteCountAsync(conn, "SELECT COUNT(*) FROM academic_programs WHERE is_active = 1;");
        ActiveCurriculaCount = await ExecuteCountAsync(conn, "SELECT COUNT(*) FROM curricula WHERE is_active = 1;");
        OpenOfferingsCount = await ExecuteCountAsync(conn,
            "SELECT COUNT(*) FROM subject_offerings so INNER JOIN academic_terms t ON t.id = so.academic_term_id WHERE t.is_current = 1 AND so.status = 'Open';");
        PendingEnrollmentsCount = await ExecuteCountAsync(conn, "SELECT COUNT(*) FROM enrollments WHERE status = 'Pending Validation';");
        SubmittedGradesCount = await ExecuteCountAsync(conn, "SELECT COUNT(*) FROM grades WHERE validation_status = 'Submitted';");

        const string pendingSql = @"
            SELECT e.id, e.enrollment_reference, s.student_number,
                   CONCAT(u.last_name, ', ', u.first_name) AS student_name,
                   ap.program_code, e.total_enrolled_units, e.submitted_at
            FROM enrollments e
            INNER JOIN students s ON s.id = e.student_id
            INNER JOIN users u ON u.id = s.user_id
            INNER JOIN academic_programs ap ON ap.id = s.academic_program_id
            WHERE e.status = 'Pending Validation'
            ORDER BY e.submitted_at ASC, e.id ASC
            LIMIT 10;";

        await using var cmd = new MySqlCommand(pendingSql, conn);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            PendingEnrollments.Add(new PendingEnrollmentSummary
            {
                Id = reader.GetUInt64("id"),
                EnrollmentReference = reader.GetString("enrollment_reference"),
                StudentNumber = reader.GetString("student_number"),
                StudentName = reader.GetString("student_name"),
                ProgramCode = reader.GetString("program_code"),
                TotalUnits = reader.GetDecimal("total_enrolled_units"),
                SubmittedAt = reader.IsDBNull(reader.GetOrdinal("submitted_at"))
                    ? null
                    : reader.GetDateTime("submitted_at")
            });
        }
    }

    private static async Task<int> ExecuteCountAsync(MySqlConnection conn, string sql)
    {
        await using var cmd = new MySqlCommand(sql, conn);
        var result = await cmd.ExecuteScalarAsync();
        return Convert.ToInt32(result ?? 0);
    }

    public sealed class PendingEnrollmentSummary
    {
        public ulong Id { get; set; }
        public string EnrollmentReference { get; set; } = "";
        public string StudentNumber { get; set; } = "";
        public string StudentName { get; set; } = "";
        public string ProgramCode { get; set; } = "";
        public decimal TotalUnits { get; set; }
        public DateTime? SubmittedAt { get; set; }
    }
}