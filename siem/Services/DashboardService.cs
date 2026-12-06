using System.Data;
using MySqlConnector;
using siem.Data;
using siem.Models;

namespace siem.Services;

/// <summary>
/// Reads summary metrics and role-specific lists from MySQL for the dashboard.
/// </summary>
public class DashboardService
{
    private readonly DatabaseHelper _db;

    public DashboardService(DatabaseHelper db)
    {
        _db = db;
    }

    /// <summary>
    /// Loads dashboard data tailored to the signed-in user's roles.
    /// </summary>
    public async Task<DashboardData> GetDashboardAsync(ulong userId, HashSet<string> roles)
    {
        var data = new DashboardData();
        await using var conn = await _db.OpenConnectionAsync();

        // 1. Load institution name
        const string settingSql = "SELECT setting_value FROM system_settings WHERE setting_key = 'institution_name' LIMIT 1;";
        await using (var cmd = new MySqlCommand(settingSql, conn))
        {
            var value = await cmd.ExecuteScalarAsync();
            if (value != null)
            {
                data.InstitutionName = value.ToString()!;
            }
        }

        // 2. Load current academic term
        const string termSql = "SELECT id, school_year, semester, status FROM academic_terms WHERE is_current = 1 LIMIT 1;";
        await using (var cmd = new MySqlCommand(termSql, conn))
        await using (var reader = await cmd.ExecuteReaderAsync())
        {
            if (await reader.ReadAsync())
            {
                data.CurrentTerm = new TermInfo
                {
                    Id = reader.GetUInt32("id"),
                    SchoolYear = reader.GetString("school_year"),
                    Semester = reader.GetString("semester"),
                    Status = reader.GetString("status")
                };
            }
        }

        uint? termId = data.CurrentTerm?.Id;

        // 3. Load overview counts
        const string countSql = @"
            SELECT
                (SELECT COUNT(*) FROM students) AS total_students,
                (SELECT COUNT(*) FROM student_documents WHERE verification_status = 'Pending') AS pending_docs,
                (SELECT COUNT(*) FROM grades WHERE validation_status IN ('Draft', 'Submitted')) AS pending_grades,
                (SELECT COUNT(*) FROM subject_offerings WHERE (@termId IS NULL OR academic_term_id = @termId) AND status = 'Open') AS open_offerings,
                (SELECT COUNT(*) FROM enrollments WHERE (@termId IS NULL OR academic_term_id = @termId) AND status = 'Enrolled') AS current_enrollments;";

        await using (var cmd = new MySqlCommand(countSql, conn))
        {
            cmd.Parameters.AddWithValue("@termId", termId.HasValue ? termId.Value : DBNull.Value);
            await using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                data.TotalStudents = Convert.ToInt32(reader["total_students"]);
                data.PendingDocuments = Convert.ToInt32(reader["pending_docs"]);
                data.PendingGrades = Convert.ToInt32(reader["pending_grades"]);
                data.OpenOfferingsCount = Convert.ToInt32(reader["open_offerings"]);
                data.CurrentEnrollments = Convert.ToInt32(reader["current_enrollments"]);
            }
        }

        // 4. Role-specific sections
        if (roles.Contains(RoleCodes.Student))
        {
            data.Student = await LoadStudentInfoAsync(conn, userId, termId);
        }

        if (roles.Contains(RoleCodes.Faculty) && termId.HasValue)
        {
            data.FacultyClasses = await LoadFacultyClassesAsync(conn, userId, termId.Value);
        }

        if (roles.Contains(RoleCodes.DeptChair))
        {
            data.DepartmentStandings = await LoadDepartmentStandingsAsync(conn, userId);
        }

        if (roles.Contains(RoleCodes.SysAdmin))
        {
            data.AuditLogs = await LoadAuditLogsAsync(conn);
        }

        if (data.CurrentTerm != null && !roles.Contains(RoleCodes.Student))
        {
            data.Offerings = await LoadOfferingsAsync(conn, data.CurrentTerm);
        }

        return data;
    }

    private static async Task<StudentInfo?> LoadStudentInfoAsync(MySqlConnection conn, ulong userId, uint? termId)
    {
        const string sql = @"
            SELECT s.id AS student_id, s.student_number, ap.program_code, ap.program_name,
                   c.curriculum_code, s.year_level, s.classification, s.academic_standing,
                   gwa.total_units_earned, gwa.cumulative_gwa
            FROM students s
            INNER JOIN academic_programs ap ON ap.id = s.academic_program_id
            INNER JOIN curricula c ON c.id = s.curriculum_id
            LEFT JOIN vw_student_cumulative_gwa gwa ON gwa.student_id = s.id
            WHERE s.user_id = @userId
            LIMIT 1;";

        ulong studentId = 0;
        StudentInfo? info = null;

        await using (var cmd = new MySqlCommand(sql, conn))
        {
            cmd.Parameters.AddWithValue("@userId", userId);
            await using var reader = await cmd.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
            {
                return null;
            }

            studentId = reader.GetUInt64("student_id");
            info = new StudentInfo
            {
                StudentNumber = reader.GetString("student_number"),
                ProgramCode = reader.GetString("program_code"),
                ProgramName = reader.GetString("program_name"),
                CurriculumCode = reader.GetString("curriculum_code"),
                YearLevel = reader.GetByte("year_level"),
                Classification = reader.GetString("classification"),
                AcademicStanding = reader.GetString("academic_standing"),
                TotalUnitsEarned = reader.IsDBNull("total_units_earned") ? 0m : reader.GetDecimal("total_units_earned"),
                CumulativeGwa = reader.IsDBNull("cumulative_gwa") ? null : reader.GetDecimal("cumulative_gwa")
            };
        }

        if (!termId.HasValue)
        {
            return info;
        }

        const string enrSql = "SELECT total_enrolled_units, status FROM enrollments WHERE student_id = @sid AND academic_term_id = @tid LIMIT 1;";
        await using (var cmd = new MySqlCommand(enrSql, conn))
        {
            cmd.Parameters.AddWithValue("@sid", studentId);
            cmd.Parameters.AddWithValue("@tid", termId.Value);
            await using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                info.CurrentUnits = reader.GetDecimal("total_enrolled_units");
                info.EnrollmentStatus = reader.GetString("status");
            }
        }

        const string subjSql = @"
            SELECT voa.subject_code, voa.subject_title, voa.section_code, ei.units_snapshot,
                   COALESCE(voa.schedule_summary, 'TBA') AS schedule_summary
            FROM enrollments e
            INNER JOIN enrollment_items ei ON ei.enrollment_id = e.id
            INNER JOIN vw_offering_availability voa ON voa.subject_offering_id = ei.subject_offering_id
            WHERE e.student_id = @sid AND e.academic_term_id = @tid AND ei.item_status = 'Enrolled'
            ORDER BY voa.subject_code;";

        await using (var cmd = new MySqlCommand(subjSql, conn))
        {
            cmd.Parameters.AddWithValue("@sid", studentId);
            cmd.Parameters.AddWithValue("@tid", termId.Value);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                info.Subjects.Add(new SubjectRow
                {
                    SubjectCode = reader.GetString("subject_code"),
                    SubjectTitle = reader.GetString("subject_title"),
                    SectionCode = reader.GetString("section_code"),
                    Units = reader.GetDecimal("units_snapshot"),
                    Schedule = reader.GetString("schedule_summary")
                });
            }
        }

        return info;
    }

    private static async Task<List<FacultyRow>> LoadFacultyClassesAsync(MySqlConnection conn, ulong userId, uint termId)
    {
        var list = new List<FacultyRow>();
        const string sql = @"
            SELECT subj.subject_code, subj.subject_title, sec.section_code, so.enrolled_count, so.max_capacity,
                   COALESCE(voa.schedule_summary, 'TBA') AS schedule_summary
            FROM subject_offerings so
            INNER JOIN faculty_profiles fp ON fp.id = so.faculty_id
            INNER JOIN subjects subj ON subj.id = so.subject_id
            INNER JOIN sections sec ON sec.id = so.section_id
            LEFT JOIN vw_offering_availability voa ON voa.subject_offering_id = so.id
            WHERE fp.user_id = @userId AND so.academic_term_id = @termId AND so.status <> 'Cancelled'
            ORDER BY subj.subject_code;";

        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@userId", userId);
        cmd.Parameters.AddWithValue("@termId", termId);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(new FacultyRow
            {
                SubjectCode = reader.GetString("subject_code"),
                SubjectTitle = reader.GetString("subject_title"),
                SectionCode = reader.GetString("section_code"),
                EnrolledCount = reader.GetUInt16("enrolled_count"),
                MaxCapacity = reader.GetUInt16("max_capacity"),
                Schedule = reader.GetString("schedule_summary")
            });
        }

        return list;
    }

    private static async Task<List<StandingRow>> LoadDepartmentStandingsAsync(MySqlConnection conn, ulong userId)
    {
        var list = new List<StandingRow>();
        const string sql = @"
            SELECT ap.program_code, s.academic_standing, COUNT(*) AS total
            FROM students s
            INNER JOIN academic_programs ap ON ap.id = s.academic_program_id
            INNER JOIN departments d ON d.id = ap.department_id
            WHERE d.chairperson_user_id = @userId
            GROUP BY ap.program_code, s.academic_standing;";

        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@userId", userId);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(new StandingRow
            {
                ProgramCode = reader.GetString("program_code"),
                Standing = reader.GetString("academic_standing"),
                Count = Convert.ToInt32(reader["total"])
            });
        }

        return list;
    }

    private static async Task<List<AuditRow>> LoadAuditLogsAsync(MySqlConnection conn)
    {
        var list = new List<AuditRow>();
        const string sql = @"
            SELECT COALESCE(u.username, 'System') AS username, al.action,
                   COALESCE(al.details, '') AS details, al.created_at
            FROM audit_logs al
            LEFT JOIN users u ON u.id = al.user_id
            ORDER BY al.created_at DESC
            LIMIT 8;";

        await using var cmd = new MySqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(new AuditRow
            {
                Username = reader.GetString("username"),
                Action = reader.GetString("action"),
                Details = reader.GetString("details"),
                CreatedAt = reader.GetDateTime("created_at")
            });
        }

        return list;
    }

    private static async Task<List<OfferingRow>> LoadOfferingsAsync(MySqlConnection conn, TermInfo term)
    {
        var list = new List<OfferingRow>();
        const string sql = @"
            SELECT subject_code, subject_title, section_code,
                   COALESCE(instructor_name, 'TBA') AS instructor_name,
                   enrolled_count, max_capacity, status,
                   COALESCE(schedule_summary, 'TBA') AS schedule_summary
            FROM vw_offering_availability
            WHERE school_year = @sy AND semester = @sem
            ORDER BY subject_code, section_code
            LIMIT 10;";

        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@sy", term.SchoolYear);
        cmd.Parameters.AddWithValue("@sem", term.Semester);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(new OfferingRow
            {
                SubjectCode = reader.GetString("subject_code"),
                SubjectTitle = reader.GetString("subject_title"),
                SectionCode = reader.GetString("section_code"),
                InstructorName = reader.GetString("instructor_name"),
                EnrolledCount = reader.GetUInt16("enrolled_count"),
                MaxCapacity = reader.GetUInt16("max_capacity"),
                Status = reader.GetString("status"),
                Schedule = reader.GetString("schedule_summary")
            });
        }

        return list;
    }
}
