using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;
using siem.Data;

namespace siem.Pages.Registrar;

[Authorize(Policy = "RegistrarOnly")]
public class ValidationModel : PageModel
{
    private readonly DatabaseHelper _db;

    public ValidationModel(DatabaseHelper db)
    {
        _db = db;
    }

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public bool IsError { get; set; }

    public uint? SelectedTermId { get; private set; }

    public List<TermOption> Terms { get; private set; } = new();
    public List<EnrollmentRow> Enrollments { get; private set; } = new();
    public List<GradeRow> Grades { get; private set; } = new();
    public List<StudentGwaRow> StudentGwas { get; private set; } = new();
    public List<AuditLogRow> RecentAuditLogs { get; private set; } = new();

    public async Task OnGetAsync(uint? termId)
    {
        await LoadAllAsync(termId);
    }

    public async Task<IActionResult> OnPostValidateEnrollmentAsync(
        uint? termId,
        ulong enrollmentId,
        string decision,
        string? remarks)
    {
        if (decision != "Enrolled" && decision != "Cancelled")
        {
            SetFlash("Invalid enrollment validation decision.", true);
            return RedirectToPage(new { termId });
        }

        ulong userId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        await using var conn = await _db.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();

        try
        {
            string? currentStatus = null;
            const string lockSql = "SELECT status FROM enrollments WHERE id = @id FOR UPDATE;";
            await using (var lockCmd = new MySqlCommand(lockSql, conn, tx))
            {
                lockCmd.Parameters.AddWithValue("@id", enrollmentId);
                var result = await lockCmd.ExecuteScalarAsync();
                currentStatus = result == null || result == DBNull.Value ? null : result.ToString();
            }

            if (currentStatus == null)
            {
                await tx.RollbackAsync();
                SetFlash("Enrollment record not found.", true);
                return RedirectToPage(new { termId });
            }

            if (currentStatus != "Pending Validation" && currentStatus != "Draft")
            {
                await tx.RollbackAsync();
                SetFlash($"Enrollment is already '{currentStatus}' and cannot be re-processed.", true);
                return RedirectToPage(new { termId });
            }

            const string updateSql = @"
                UPDATE enrollments
                SET status = @status,
                    validated_by_user_id = @uid,
                    validated_at = NOW(),
                    remarks = @remarks
                WHERE id = @id;";
            await using (var cmd = new MySqlCommand(updateSql, conn, tx))
            {
                cmd.Parameters.AddWithValue("@status", decision);
                cmd.Parameters.AddWithValue("@uid", userId);
                cmd.Parameters.AddWithValue("@remarks", string.IsNullOrWhiteSpace(remarks) ? DBNull.Value : remarks.Trim());
                cmd.Parameters.AddWithValue("@id", enrollmentId);
                await cmd.ExecuteNonQueryAsync();
            }

            if (decision == "Cancelled")
            {
                // Release reserved seats on associated subject offerings
                const string releaseSql = @"
                    UPDATE subject_offerings so
                    INNER JOIN enrollment_items ei ON ei.subject_offering_id = so.id
                    SET so.enrolled_count = GREATEST(so.enrolled_count - 1, 0),
                        so.status = IF(so.status = 'Full', 'Open', so.status)
                    WHERE ei.enrollment_id = @eid AND ei.item_status = 'Enrolled';";
                await using (var relCmd = new MySqlCommand(releaseSql, conn, tx))
                {
                    relCmd.Parameters.AddWithValue("@eid", enrollmentId);
                    await relCmd.ExecuteNonQueryAsync();
                }

                const string dropItemsSql = @"
                    UPDATE enrollment_items
                    SET item_status = 'Dropped', dropped_at = NOW()
                    WHERE enrollment_id = @eid AND item_status = 'Enrolled';";
                await using (var dropCmd = new MySqlCommand(dropItemsSql, conn, tx))
                {
                    dropCmd.Parameters.AddWithValue("@eid", enrollmentId);
                    await dropCmd.ExecuteNonQueryAsync();
                }
            }

            await tx.CommitAsync();
            SetFlash(decision == "Enrolled"
                ? "Student enrollment approved and marked as Enrolled."
                : "Enrollment rejected/cancelled and subject slots released.");
        }
        catch (MySqlException ex)
        {
            await tx.RollbackAsync();
            SetFlash($"Unable to update enrollment: {ex.Message}", true);
        }

        return RedirectToPage(new { termId });
    }

    public async Task<IActionResult> OnPostUpdateGradeStatusAsync(
        uint? termId,
        ulong gradeId,
        string newStatus)
    {
        string[] allowed = { "Validated", "Locked", "Draft" };
        if (!allowed.Contains(newStatus))
        {
            SetFlash("Invalid grade validation status.", true);
            return RedirectToPage(new { termId });
        }

        ulong userId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        await using var conn = await _db.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();

        try
        {
            string? currentGradeCode = null;
            string currentRemarks = "";
            string currentStatus = "";

            const string selectSql = @"
                SELECT final_grade_code, remarks, validation_status
                FROM grades
                WHERE id = @id
                FOR UPDATE;";
            await using (var selCmd = new MySqlCommand(selectSql, conn, tx))
            {
                selCmd.Parameters.AddWithValue("@id", gradeId);
                await using var r = await selCmd.ExecuteReaderAsync();
                if (!await r.ReadAsync())
                {
                    await tx.RollbackAsync();
                    SetFlash("Grade record not found.", true);
                    return RedirectToPage(new { termId });
                }

                currentGradeCode = r.IsDBNull(r.GetOrdinal("final_grade_code")) ? null : r.GetString("final_grade_code");
                currentRemarks = r.GetString("remarks");
                currentStatus = r.GetString("validation_status");
            }

            if (currentStatus == "Locked")
            {
                await tx.RollbackAsync();
                SetFlash("Locked grades cannot be modified.", true);
                return RedirectToPage(new { termId });
            }

            const string updateSql = @"
                UPDATE grades
                SET validation_status = @newStatus,
                    validated_by_user_id = @uid,
                    validated_at = NOW()
                WHERE id = @id;";
            await using (var updCmd = new MySqlCommand(updateSql, conn, tx))
            {
                updCmd.Parameters.AddWithValue("@newStatus", newStatus);
                updCmd.Parameters.AddWithValue("@uid", userId);
                updCmd.Parameters.AddWithValue("@id", gradeId);
                await updCmd.ExecuteNonQueryAsync();
            }

            const string logSql = @"
                INSERT INTO grade_audit_logs
                    (grade_id, old_grade_code, new_grade_code, old_remarks, new_remarks, change_reason, changed_by_user_id)
                VALUES
                    (@gid, @oldCode, @newCode, @oldRem, @newRem, @reason, @uid);";
            await using (var logCmd = new MySqlCommand(logSql, conn, tx))
            {
                logCmd.Parameters.AddWithValue("@gid", gradeId);
                logCmd.Parameters.AddWithValue("@oldCode", (object?)currentGradeCode ?? DBNull.Value);
                logCmd.Parameters.AddWithValue("@newCode", (object?)currentGradeCode ?? DBNull.Value);
                logCmd.Parameters.AddWithValue("@oldRem", currentRemarks);
                logCmd.Parameters.AddWithValue("@newRem", currentRemarks);
                logCmd.Parameters.AddWithValue("@reason", $"Registrar changed grade status: {currentStatus} -> {newStatus}");
                logCmd.Parameters.AddWithValue("@uid", userId);
                await logCmd.ExecuteNonQueryAsync();
            }

            await tx.CommitAsync();
            SetFlash($"Grade status updated from '{currentStatus}' to '{newStatus}'.");
        }
        catch (MySqlException ex)
        {
            await tx.RollbackAsync();
            SetFlash($"Unable to update grade status: {ex.Message}", true);
        }

        return RedirectToPage(new { termId });
    }

    public async Task<IActionResult> OnPostBulkGradeActionAsync(uint termId, string targetStatus)
    {
        if (targetStatus != "Validated" && targetStatus != "Locked")
        {
            SetFlash("Invalid bulk grade action.", true);
            return RedirectToPage(new { termId });
        }

        string sourceStatus = targetStatus == "Validated" ? "Submitted" : "Validated";
        ulong userId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        await using var conn = await _db.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();

        try
        {
            var targetGrades = new List<(ulong Id, string? GradeCode, string Remarks)>();
            const string findSql = @"
                SELECT g.id, g.final_grade_code, g.remarks
                FROM grades g
                INNER JOIN enrollment_items ei ON ei.id = g.enrollment_item_id
                INNER JOIN enrollments e ON e.id = ei.enrollment_id
                WHERE e.academic_term_id = @termId AND g.validation_status = @srcStatus
                FOR UPDATE;";
            await using (var findCmd = new MySqlCommand(findSql, conn, tx))
            {
                findCmd.Parameters.AddWithValue("@termId", termId);
                findCmd.Parameters.AddWithValue("@srcStatus", sourceStatus);
                await using var r = await findCmd.ExecuteReaderAsync();
                while (await r.ReadAsync())
                {
                    targetGrades.Add((
                        r.GetUInt64("id"),
                        r.IsDBNull(r.GetOrdinal("final_grade_code")) ? null : r.GetString("final_grade_code"),
                        r.GetString("remarks")
                    ));
                }
            }

            if (targetGrades.Count == 0)
            {
                await tx.RollbackAsync();
                SetFlash($"No '{sourceStatus}' grades found to update for this term.");
                return RedirectToPage(new { termId });
            }

            const string updSql = @"
                UPDATE grades g
                INNER JOIN enrollment_items ei ON ei.id = g.enrollment_item_id
                INNER JOIN enrollments e ON e.id = ei.enrollment_id
                SET g.validation_status = @dstStatus,
                    g.validated_by_user_id = @uid,
                    g.validated_at = NOW()
                WHERE e.academic_term_id = @termId AND g.validation_status = @srcStatus;";
            await using (var updCmd = new MySqlCommand(updSql, conn, tx))
            {
                updCmd.Parameters.AddWithValue("@dstStatus", targetStatus);
                updCmd.Parameters.AddWithValue("@srcStatus", sourceStatus);
                updCmd.Parameters.AddWithValue("@uid", userId);
                updCmd.Parameters.AddWithValue("@termId", termId);
                await updCmd.ExecuteNonQueryAsync();
            }

            foreach (var g in targetGrades)
            {
                const string logSql = @"
                    INSERT INTO grade_audit_logs
                        (grade_id, old_grade_code, new_grade_code, old_remarks, new_remarks, change_reason, changed_by_user_id)
                    VALUES
                        (@gid, @code, @code, @rem, @rem, @reason, @uid);";
                await using var logCmd = new MySqlCommand(logSql, conn, tx);
                logCmd.Parameters.AddWithValue("@gid", g.Id);
                logCmd.Parameters.AddWithValue("@code", (object?)g.GradeCode ?? DBNull.Value);
                logCmd.Parameters.AddWithValue("@rem", g.Remarks);
                logCmd.Parameters.AddWithValue("@reason", $"Registrar bulk status update: {sourceStatus} -> {targetStatus}");
                logCmd.Parameters.AddWithValue("@uid", userId);
                await logCmd.ExecuteNonQueryAsync();
            }

            await tx.CommitAsync();
            SetFlash($"{targetGrades.Count} grade record(s) moved from '{sourceStatus}' to '{targetStatus}'.");
        }
        catch (MySqlException ex)
        {
            await tx.RollbackAsync();
            SetFlash($"Bulk update failed: {ex.Message}", true);
        }

        return RedirectToPage(new { termId });
    }

    private async Task LoadAllAsync(uint? requestedTermId)
    {
        await using var conn = await _db.OpenConnectionAsync();

        // Academic Terms
        await using (var cmd = new MySqlCommand(
            "SELECT id, school_year, semester, is_current, status FROM academic_terms ORDER BY is_current DESC, id DESC;", conn))
        await using (var r = await cmd.ExecuteReaderAsync())
        {
            while (await r.ReadAsync())
            {
                Terms.Add(new TermOption
                {
                    Id = r.GetUInt32("id"),
                    SchoolYear = r.GetString("school_year"),
                    Semester = r.GetString("semester"),
                    IsCurrent = r.GetBoolean("is_current"),
                    Status = r.GetString("status")
                });
            }
        }

        if (Terms.Count > 0)
        {
            var selected = requestedTermId.HasValue
                ? Terms.FirstOrDefault(t => t.Id == requestedTermId.Value)
                : Terms.FirstOrDefault(t => t.IsCurrent);
            selected ??= Terms[0];
            SelectedTermId = selected.Id;
        }

        if (SelectedTermId.HasValue)
        {
            // Enrollments for term
            const string enrollSql = @"
                SELECT e.id, e.enrollment_reference, e.year_level_snapshot,
                       e.max_allowed_units, e.total_enrolled_units, e.status,
                       e.submitted_at, e.validated_at, e.remarks,
                       s.student_number, CONCAT(u.last_name, ', ', u.first_name) AS student_name,
                       ap.program_code,
                       (
                           SELECT GROUP_CONCAT(CONCAT(subj.subject_code, ' [', sec.section_code, ']') SEPARATOR ', ')
                           FROM enrollment_items ei
                           INNER JOIN subject_offerings so ON so.id = ei.subject_offering_id
                           INNER JOIN subjects subj ON subj.id = ei.subject_id
                           INNER JOIN sections sec ON sec.id = so.section_id
                           WHERE ei.enrollment_id = e.id AND ei.item_status = 'Enrolled'
                       ) AS subjects_summary
                FROM enrollments e
                INNER JOIN students s ON s.id = e.student_id
                INNER JOIN users u ON u.id = s.user_id
                INNER JOIN academic_programs ap ON ap.id = s.academic_program_id
                WHERE e.academic_term_id = @termId
                ORDER BY FIELD(e.status, 'Pending Validation', 'Draft', 'Enrolled', 'Cancelled', 'Dropped'),
                         e.submitted_at ASC, e.id DESC;";
            await using (var cmd = new MySqlCommand(enrollSql, conn))
            {
                cmd.Parameters.AddWithValue("@termId", SelectedTermId.Value);
                await using var r = await cmd.ExecuteReaderAsync();
                while (await r.ReadAsync())
                {
                    Enrollments.Add(new EnrollmentRow
                    {
                        Id = r.GetUInt64("id"),
                        EnrollmentReference = r.GetString("enrollment_reference"),
                        YearLevel = r.GetByte("year_level_snapshot"),
                        MaxUnits = r.GetDecimal("max_allowed_units"),
                        TotalUnits = r.GetDecimal("total_enrolled_units"),
                        Status = r.GetString("status"),
                        SubmittedAt = r.IsDBNull(r.GetOrdinal("submitted_at")) ? null : r.GetDateTime("submitted_at"),
                        ValidatedAt = r.IsDBNull(r.GetOrdinal("validated_at")) ? null : r.GetDateTime("validated_at"),
                        Remarks = r.IsDBNull(r.GetOrdinal("remarks")) ? null : r.GetString("remarks"),
                        StudentNumber = r.GetString("student_number"),
                        StudentName = r.GetString("student_name"),
                        ProgramCode = r.GetString("program_code"),
                        SubjectsSummary = r.IsDBNull(r.GetOrdinal("subjects_summary")) ? "" : r.GetString("subjects_summary")
                    });
                }
            }

            // Grades for term
            const string gradesSql = @"
                SELECT g.id AS grade_id, g.midterm_percentage, g.final_term_percentage,
                       g.computed_percentage, g.final_grade_code, g.grade_point,
                       g.remarks, g.validation_status,
                       s.student_number, CONCAT(su.last_name, ', ', su.first_name) AS student_name,
                       subj.subject_code, sec.section_code,
                       COALESCE(CONCAT(fu.last_name, ', ', fu.first_name), 'Unassigned') AS faculty_name
                FROM grades g
                INNER JOIN enrollment_items ei ON ei.id = g.enrollment_item_id
                INNER JOIN enrollments e ON e.id = ei.enrollment_id
                INNER JOIN students s ON s.id = e.student_id
                INNER JOIN users su ON su.id = s.user_id
                INNER JOIN subject_offerings so ON so.id = ei.subject_offering_id
                INNER JOIN subjects subj ON subj.id = ei.subject_id
                INNER JOIN sections sec ON sec.id = so.section_id
                LEFT JOIN faculty_profiles fp ON fp.id = g.encoded_by_faculty_id
                LEFT JOIN users fu ON fu.id = fp.user_id
                WHERE e.academic_term_id = @termId
                ORDER BY FIELD(g.validation_status, 'Submitted', 'Validated', 'Draft', 'Locked'),
                         subj.subject_code, su.last_name;";
            await using (var cmd = new MySqlCommand(gradesSql, conn))
            {
                cmd.Parameters.AddWithValue("@termId", SelectedTermId.Value);
                await using var r = await cmd.ExecuteReaderAsync();
                while (await r.ReadAsync())
                {
                    Grades.Add(new GradeRow
                    {
                        GradeId = r.GetUInt64("grade_id"),
                        MidtermPercentage = r.IsDBNull(r.GetOrdinal("midterm_percentage")) ? null : r.GetDecimal("midterm_percentage"),
                        FinalTermPercentage = r.IsDBNull(r.GetOrdinal("final_term_percentage")) ? null : r.GetDecimal("final_term_percentage"),
                        ComputedPercentage = r.IsDBNull(r.GetOrdinal("computed_percentage")) ? null : r.GetDecimal("computed_percentage"),
                        FinalGradeCode = r.IsDBNull(r.GetOrdinal("final_grade_code")) ? null : r.GetString("final_grade_code"),
                        GradePoint = r.IsDBNull(r.GetOrdinal("grade_point")) ? null : r.GetDecimal("grade_point"),
                        Remarks = r.GetString("remarks"),
                        ValidationStatus = r.GetString("validation_status"),
                        StudentNumber = r.GetString("student_number"),
                        StudentName = r.GetString("student_name"),
                        SubjectCode = r.GetString("subject_code"),
                        SectionCode = r.GetString("section_code"),
                        FacultyName = r.GetString("faculty_name")
                    });
                }
            }
        }

        // Student Cumulative GWA View
        await using (var cmd = new MySqlCommand(@"
            SELECT student_number, student_name, program_code, academic_standing, total_units_earned, cumulative_gwa
            FROM vw_student_cumulative_gwa
            ORDER BY student_number ASC
            LIMIT 25;", conn))
        await using (var r = await cmd.ExecuteReaderAsync())
        {
            while (await r.ReadAsync())
            {
                StudentGwas.Add(new StudentGwaRow
                {
                    StudentNumber = r.GetString("student_number"),
                    StudentName = r.GetString("student_name"),
                    ProgramCode = r.GetString("program_code"),
                    AcademicStanding = r.GetString("academic_standing"),
                    TotalUnitsEarned = r.GetDecimal("total_units_earned"),
                    CumulativeGwa = r.IsDBNull(r.GetOrdinal("cumulative_gwa")) ? null : r.GetDecimal("cumulative_gwa")
                });
            }
        }

        // Recent Grade Audit Logs
        await using (var cmd = new MySqlCommand(@"
            SELECT gal.old_grade_code, gal.new_grade_code, gal.change_reason, gal.changed_at,
                   s.student_number, subj.subject_code,
                   CONCAT(u.first_name, ' ', u.last_name) AS changed_by_name
            FROM grade_audit_logs gal
            INNER JOIN grades g ON g.id = gal.grade_id
            INNER JOIN enrollment_items ei ON ei.id = g.enrollment_item_id
            INNER JOIN enrollments e ON e.id = ei.enrollment_id
            INNER JOIN students s ON s.id = e.student_id
            INNER JOIN subjects subj ON subj.id = ei.subject_id
            INNER JOIN users u ON u.id = gal.changed_by_user_id
            ORDER BY gal.changed_at DESC, gal.id DESC
            LIMIT 15;", conn))
        await using (var r = await cmd.ExecuteReaderAsync())
        {
            while (await r.ReadAsync())
            {
                RecentAuditLogs.Add(new AuditLogRow
                {
                    OldGradeCode = r.IsDBNull(r.GetOrdinal("old_grade_code")) ? null : r.GetString("old_grade_code"),
                    NewGradeCode = r.IsDBNull(r.GetOrdinal("new_grade_code")) ? null : r.GetString("new_grade_code"),
                    ChangeReason = r.GetString("change_reason"),
                    ChangedAt = r.GetDateTime("changed_at"),
                    StudentNumber = r.GetString("student_number"),
                    SubjectCode = r.GetString("subject_code"),
                    ChangedByName = r.GetString("changed_by_name")
                });
            }
        }
    }

    private void SetFlash(string message, bool isError = false)
    {
        StatusMessage = message;
        IsError = isError;
    }

    public sealed class TermOption
    {
        public uint Id { get; set; }
        public string SchoolYear { get; set; } = "";
        public string Semester { get; set; } = "";
        public bool IsCurrent { get; set; }
        public string Status { get; set; } = "";
    }

    public sealed class EnrollmentRow
    {
        public ulong Id { get; set; }
        public string EnrollmentReference { get; set; } = "";
        public byte YearLevel { get; set; }
        public decimal MaxUnits { get; set; }
        public decimal TotalUnits { get; set; }
        public string Status { get; set; } = "";
        public DateTime? SubmittedAt { get; set; }
        public DateTime? ValidatedAt { get; set; }
        public string? Remarks { get; set; }
        public string StudentNumber { get; set; } = "";
        public string StudentName { get; set; } = "";
        public string ProgramCode { get; set; } = "";
        public string SubjectsSummary { get; set; } = "";
    }

    public sealed class GradeRow
    {
        public ulong GradeId { get; set; }
        public decimal? MidtermPercentage { get; set; }
        public decimal? FinalTermPercentage { get; set; }
        public decimal? ComputedPercentage { get; set; }
        public string? FinalGradeCode { get; set; }
        public decimal? GradePoint { get; set; }
        public string Remarks { get; set; } = "";
        public string ValidationStatus { get; set; } = "";
        public string StudentNumber { get; set; } = "";
        public string StudentName { get; set; } = "";
        public string SubjectCode { get; set; } = "";
        public string SectionCode { get; set; } = "";
        public string FacultyName { get; set; } = "";
    }

    public sealed class StudentGwaRow
    {
        public string StudentNumber { get; set; } = "";
        public string StudentName { get; set; } = "";
        public string ProgramCode { get; set; } = "";
        public string AcademicStanding { get; set; } = "";
        public decimal TotalUnitsEarned { get; set; }
        public decimal? CumulativeGwa { get; set; }
    }

    public sealed class AuditLogRow
    {
        public string? OldGradeCode { get; set; }
        public string? NewGradeCode { get; set; }
        public string ChangeReason { get; set; } = "";
        public DateTime ChangedAt { get; set; }
        public string StudentNumber { get; set; } = "";
        public string SubjectCode { get; set; } = "";
        public string ChangedByName { get; set; } = "";
    }
}
