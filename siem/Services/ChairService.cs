using System.Data;
using MySqlConnector;
using siem.Data;
using siem.Models;

namespace siem.Services;

/// <summary>
/// Provides read-only academic performance and offering monitoring scoped to a Department Chairperson's department(s).
/// </summary>
public class ChairService
{
    private readonly DatabaseHelper _db;

    public ChairService(DatabaseHelper db)
    {
        _db = db;
    }

    /// <summary>
    /// Gets the department(s) chaired by the specified user.
    /// </summary>
    public async Task<List<ChairDepartmentInfo>> GetAssignedDepartmentsAsync(ulong chairUserId)
    {
        var list = new List<ChairDepartmentInfo>();
        await using var conn = await _db.OpenConnectionAsync();

        const string sql = @"
            SELECT id, department_code, department_name
            FROM departments
            WHERE chairperson_user_id = @uid AND is_active = 1
            ORDER BY department_code;";

        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@uid", chairUserId);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(new ChairDepartmentInfo
            {
                Id = reader.GetUInt32("id"),
                Code = reader.GetString("department_code"),
                Name = reader.GetString("department_name")
            });
        }

        return list;
    }

    /// <summary>
    /// Gets academic programs under the chairperson's department(s).
    /// </summary>
    public async Task<List<ProgramOption>> GetDepartmentProgramsAsync(ulong chairUserId)
    {
        var list = new List<ProgramOption>();
        await using var conn = await _db.OpenConnectionAsync();

        const string sql = @"
            SELECT ap.id, ap.program_code, ap.program_name
            FROM academic_programs ap
            INNER JOIN departments d ON d.id = ap.department_id
            WHERE d.chairperson_user_id = @uid AND ap.is_active = 1
            ORDER BY ap.program_code;";

        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@uid", chairUserId);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(new ProgramOption
            {
                Id = reader.GetUInt32("id"),
                Code = reader.GetString("program_code"),
                Name = reader.GetString("program_name")
            });
        }

        return list;
    }

    /// <summary>
    /// Lists students and their academic performance (GWA, earned units, failed/INC counts) inside the chairperson's department.
    /// </summary>
    public async Task<List<StudentPerformanceRow>> GetStudentPerformanceAsync(
        ulong chairUserId,
        string? programCode,
        byte? yearLevel,
        string? standing,
        string? search)
    {
        var list = new List<StudentPerformanceRow>();
        await using var conn = await _db.OpenConnectionAsync();

        const string sql = @"
            SELECT
                s.id AS student_id,
                s.student_number,
                CONCAT(u.last_name, ', ', u.first_name) AS student_name,
                ap.program_code,
                c.curriculum_code,
                s.year_level,
                s.classification,
                s.academic_standing,
                COALESCE(gwa.total_units_earned, 0.0) AS units_earned,
                gwa.cumulative_gwa,
                SUM(CASE WHEN g.remarks = 'Failed' AND g.validation_status IN ('Validated', 'Locked') THEN 1 ELSE 0 END) AS failed_count,
                SUM(CASE WHEN g.remarks = 'INC' AND g.validation_status IN ('Validated', 'Locked') THEN 1 ELSE 0 END) AS inc_count
            FROM students s
            INNER JOIN users u ON u.id = s.user_id
            INNER JOIN academic_programs ap ON ap.id = s.academic_program_id
            INNER JOIN departments d ON d.id = ap.department_id
            INNER JOIN curricula c ON c.id = s.curriculum_id
            LEFT JOIN vw_student_cumulative_gwa gwa ON gwa.student_id = s.id
            LEFT JOIN enrollments e ON e.student_id = s.id AND e.status = 'Enrolled'
            LEFT JOIN enrollment_items ei ON ei.enrollment_id = e.id
            LEFT JOIN grades g ON g.enrollment_item_id = ei.id
            WHERE d.chairperson_user_id = @uid
              AND (@program = '' OR ap.program_code = @program)
              AND (@yearLevel IS NULL OR s.year_level = @yearLevel)
              AND (@standing = '' OR s.academic_standing = @standing)
              AND (@search = '' OR s.student_number LIKE @pattern OR u.first_name LIKE @pattern OR u.last_name LIKE @pattern)
            GROUP BY
                s.id, s.student_number, u.last_name, u.first_name, ap.program_code,
                c.curriculum_code, s.year_level, s.classification, s.academic_standing,
                gwa.total_units_earned, gwa.cumulative_gwa
            ORDER BY ap.program_code, s.year_level, u.last_name, u.first_name;";

        string cleanSearch = (search ?? "").Trim();
        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@uid", chairUserId);
        cmd.Parameters.AddWithValue("@program", (programCode ?? "").Trim());
        cmd.Parameters.AddWithValue("@yearLevel", yearLevel.HasValue ? yearLevel.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@standing", (standing ?? "").Trim());
        cmd.Parameters.AddWithValue("@search", cleanSearch);
        cmd.Parameters.AddWithValue("@pattern", "%" + cleanSearch + "%");

        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(new StudentPerformanceRow
            {
                StudentId = reader.GetUInt64("student_id"),
                StudentNumber = reader.GetString("student_number"),
                StudentName = reader.GetString("student_name"),
                ProgramCode = reader.GetString("program_code"),
                CurriculumCode = reader.GetString("curriculum_code"),
                YearLevel = reader.GetByte("year_level"),
                Classification = reader.GetString("classification"),
                AcademicStanding = reader.GetString("academic_standing"),
                UnitsEarned = reader.GetDecimal("units_earned"),
                CumulativeGwa = reader.IsDBNull("cumulative_gwa") ? null : reader.GetDecimal("cumulative_gwa"),
                FailedCount = Convert.ToInt32(reader["failed_count"]),
                IncCount = Convert.ToInt32(reader["inc_count"])
            });
        }

        return list;
    }

    /// <summary>
    /// Aggregates validated pass/fail/INC rates by subject for students in the chairperson's department.
    /// </summary>
    public async Task<List<SubjectPerformanceRow>> GetSubjectPerformanceAsync(ulong chairUserId)
    {
        var list = new List<SubjectPerformanceRow>();
        await using var conn = await _db.OpenConnectionAsync();

        const string sql = @"
            SELECT
                subj.subject_code,
                subj.subject_title,
                COUNT(g.id) AS total_graded,
                SUM(CASE WHEN g.remarks = 'Passed' THEN 1 ELSE 0 END) AS passed_count,
                SUM(CASE WHEN g.remarks = 'Failed' THEN 1 ELSE 0 END) AS failed_count,
                SUM(CASE WHEN g.remarks = 'INC' THEN 1 ELSE 0 END) AS inc_count,
                ROUND(AVG(g.grade_point), 4) AS avg_grade_point
            FROM grades g
            INNER JOIN enrollment_items ei ON ei.id = g.enrollment_item_id
            INNER JOIN enrollments e ON e.id = ei.enrollment_id
            INNER JOIN students s ON s.id = e.student_id
            INNER JOIN academic_programs ap ON ap.id = s.academic_program_id
            INNER JOIN departments d ON d.id = ap.department_id
            INNER JOIN subjects subj ON subj.id = ei.subject_id
            WHERE d.chairperson_user_id = @uid
              AND g.validation_status IN ('Validated', 'Locked')
            GROUP BY subj.subject_code, subj.subject_title
            ORDER BY subj.subject_code;";

        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@uid", chairUserId);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(new SubjectPerformanceRow
            {
                SubjectCode = reader.GetString("subject_code"),
                SubjectTitle = reader.GetString("subject_title"),
                TotalGraded = Convert.ToInt32(reader["total_graded"]),
                PassedCount = Convert.ToInt32(reader["passed_count"]),
                FailedCount = Convert.ToInt32(reader["failed_count"]),
                IncCount = Convert.ToInt32(reader["inc_count"]),
                AverageGradePoint = reader.IsDBNull("avg_grade_point") ? null : reader.GetDecimal("avg_grade_point")
            });
        }

        return list;
    }

    /// <summary>
    /// Loads a student's profile and grades ONLY if the student belongs to the chairperson's department.
    /// </summary>
    public async Task<(ChairStudentHeader? Header, List<StudentGradeRecordRow> Grades)> GetStudentGradesAsync(ulong chairUserId, ulong studentId)
    {
        await using var conn = await _db.OpenConnectionAsync();

        const string headerSql = @"
            SELECT
                s.id AS student_id,
                s.student_number,
                CONCAT(u.first_name, ' ', u.last_name) AS full_name,
                ap.program_code,
                ap.program_name,
                c.curriculum_code,
                s.year_level,
                s.classification,
                s.academic_standing,
                COALESCE(gwa.total_units_earned, 0.0) AS units_earned,
                gwa.cumulative_gwa
            FROM students s
            INNER JOIN users u ON u.id = s.user_id
            INNER JOIN academic_programs ap ON ap.id = s.academic_program_id
            INNER JOIN departments d ON d.id = ap.department_id
            INNER JOIN curricula c ON c.id = s.curriculum_id
            LEFT JOIN vw_student_cumulative_gwa gwa ON gwa.student_id = s.id
            WHERE s.id = @studentId
              AND d.chairperson_user_id = @chairUserId
            LIMIT 1;";

        ChairStudentHeader? header = null;
        await using (var cmd = new MySqlCommand(headerSql, conn))
        {
            cmd.Parameters.AddWithValue("@studentId", studentId);
            cmd.Parameters.AddWithValue("@chairUserId", chairUserId);
            await using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                header = new ChairStudentHeader
                {
                    StudentId = reader.GetUInt64("student_id"),
                    StudentNumber = reader.GetString("student_number"),
                    FullName = reader.GetString("full_name"),
                    ProgramCode = reader.GetString("program_code"),
                    ProgramName = reader.GetString("program_name"),
                    CurriculumCode = reader.GetString("curriculum_code"),
                    YearLevel = reader.GetByte("year_level"),
                    Classification = reader.GetString("classification"),
                    AcademicStanding = reader.GetString("academic_standing"),
                    UnitsEarned = reader.GetDecimal("units_earned"),
                    CumulativeGwa = reader.IsDBNull("cumulative_gwa") ? null : reader.GetDecimal("cumulative_gwa")
                };
            }
        }

        var grades = new List<StudentGradeRecordRow>();
        if (header == null)
        {
            return (null, grades);
        }

        const string gradesSql = @"
            SELECT
                term.school_year,
                term.semester,
                subj.subject_code,
                subj.subject_title,
                ei.units_snapshot,
                COALESCE(g.final_grade_code, '-') AS final_grade_code,
                COALESCE(g.remarks, 'In Progress') AS remarks,
                COALESCE(g.validation_status, 'Pending') AS validation_status
            FROM enrollments e
            INNER JOIN academic_terms term ON term.id = e.academic_term_id
            INNER JOIN enrollment_items ei ON ei.enrollment_id = e.id
            INNER JOIN subjects subj ON subj.id = ei.subject_id
            LEFT JOIN grades g ON g.enrollment_item_id = ei.id
            WHERE e.student_id = @studentId AND e.status = 'Enrolled'
            ORDER BY term.school_year DESC, FIELD(term.semester, 'Summer', '2nd Semester', '1st Semester'), subj.subject_code;";

        await using (var cmd = new MySqlCommand(gradesSql, conn))
        {
            cmd.Parameters.AddWithValue("@studentId", studentId);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                grades.Add(new StudentGradeRecordRow
                {
                    SchoolYear = reader.GetString("school_year"),
                    Semester = reader.GetString("semester"),
                    SubjectCode = reader.GetString("subject_code"),
                    SubjectTitle = reader.GetString("subject_title"),
                    Units = reader.GetDecimal("units_snapshot"),
                    FinalGradeCode = reader.GetString("final_grade_code"),
                    Remarks = reader.GetString("remarks"),
                    ValidationStatus = reader.GetString("validation_status")
                });
            }
        }

        return (header, grades);
    }

    /// <summary>
    /// Lists current-term subject offerings for programs under the chairperson's department.
    /// </summary>
    public async Task<List<ChairOfferingRow>> GetDepartmentOfferingsAsync(ulong chairUserId)
    {
        var list = new List<ChairOfferingRow>();
        await using var conn = await _db.OpenConnectionAsync();

        const string sql = @"
            SELECT
                ap.program_code,
                subj.subject_code,
                subj.subject_title,
                sec.section_code,
                COALESCE(CONCAT(fu.first_name, ' ', fu.last_name), 'TBA') AS instructor_name,
                so.enrolled_count,
                so.max_capacity,
                so.status,
                COALESCE(voa.schedule_summary, 'TBA') AS schedule_summary
            FROM subject_offerings so
            INNER JOIN academic_terms term ON term.id = so.academic_term_id AND term.is_current = 1
            INNER JOIN sections sec ON sec.id = so.section_id
            INNER JOIN academic_programs ap ON ap.id = sec.academic_program_id
            INNER JOIN departments d ON d.id = ap.department_id
            INNER JOIN subjects subj ON subj.id = so.subject_id
            LEFT JOIN faculty_profiles fp ON fp.id = so.faculty_id
            LEFT JOIN users fu ON fu.id = fp.user_id
            LEFT JOIN vw_offering_availability voa ON voa.subject_offering_id = so.id
            WHERE d.chairperson_user_id = @uid
            ORDER BY ap.program_code, sec.section_code, subj.subject_code;";

        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@uid", chairUserId);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(new ChairOfferingRow
            {
                ProgramCode = reader.GetString("program_code"),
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
