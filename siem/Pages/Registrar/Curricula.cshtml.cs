using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;
using siem.Data;

namespace siem.Pages.Registrar;

[Authorize(Policy = "RegistrarOrAdmin")]
public class CurriculaModel : PageModel
{
    private readonly DatabaseHelper _db;

    public CurriculaModel(DatabaseHelper db)
    {
        _db = db;
    }

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public bool IsError { get; set; }

    public uint? SelectedCurriculumId { get; private set; }
    public CurriculumRow? SelectedCurriculum { get; private set; }

    public List<DepartmentRow> Departments { get; private set; } = new();
    public List<ProgramRow> Programs { get; private set; } = new();
    public List<SubjectRow> Subjects { get; private set; } = new();
    public List<CurriculumRow> Curricula { get; private set; } = new();
    public List<CurriculumSubjectRow> SelectedCurriculumSubjects { get; private set; } = new();

    public async Task OnGetAsync(uint? curriculumId)
    {
        await LoadAllAsync(curriculumId);
    }

    public async Task<IActionResult> OnPostAddDepartmentAsync(string departmentCode, string departmentName)
    {
        if (string.IsNullOrWhiteSpace(departmentCode) || string.IsNullOrWhiteSpace(departmentName))
        {
            SetFlash("Department code and name are required.", true);
            return RedirectToPage();
        }

        try
        {
            await using var conn = await _db.OpenConnectionAsync();
            const string sql = @"
                INSERT INTO departments (department_code, department_name, is_active)
                VALUES (@code, @name, 1);";
            await using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@code", departmentCode.Trim().ToUpperInvariant());
            cmd.Parameters.AddWithValue("@name", departmentName.Trim());
            await cmd.ExecuteNonQueryAsync();
            SetFlash($"Department '{departmentCode.Trim().ToUpperInvariant()}' added.");
        }
        catch (MySqlException ex)
        {
            SetFlash($"Unable to add department: {ex.Message}", true);
        }

        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostAddProgramAsync(uint departmentId, string programCode, string programName, byte durationYears)
    {
        if (departmentId == 0 || string.IsNullOrWhiteSpace(programCode) || string.IsNullOrWhiteSpace(programName))
        {
            SetFlash("Department, program code, and program name are required.", true);
            return RedirectToPage();
        }

        try
        {
            await using var conn = await _db.OpenConnectionAsync();
            const string sql = @"
                INSERT INTO academic_programs (department_id, program_code, program_name, degree_level, duration_years, is_active)
                VALUES (@deptId, @code, @name, 'Bachelor', @years, 1);";
            await using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@deptId", departmentId);
            cmd.Parameters.AddWithValue("@code", programCode.Trim().ToUpperInvariant());
            cmd.Parameters.AddWithValue("@name", programName.Trim());
            cmd.Parameters.AddWithValue("@years", durationYears);
            await cmd.ExecuteNonQueryAsync();
            SetFlash($"Academic program '{programCode.Trim().ToUpperInvariant()}' added.");
        }
        catch (MySqlException ex)
        {
            SetFlash($"Unable to add program: {ex.Message}", true);
        }

        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostAddSubjectAsync(string subjectCode, string subjectTitle, decimal lectureUnits, decimal labUnits)
    {
        if (string.IsNullOrWhiteSpace(subjectCode) || string.IsNullOrWhiteSpace(subjectTitle))
        {
            SetFlash("Subject code and title are required.", true);
            return RedirectToPage();
        }

        decimal totalUnits = lectureUnits + labUnits;
        try
        {
            await using var conn = await _db.OpenConnectionAsync();
            const string sql = @"
                INSERT INTO subjects (subject_code, subject_title, lecture_units, lab_units, total_units, is_active)
                VALUES (@code, @title, @lec, @lab, @total, 1);";
            await using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@code", subjectCode.Trim().ToUpperInvariant());
            cmd.Parameters.AddWithValue("@title", subjectTitle.Trim());
            cmd.Parameters.AddWithValue("@lec", lectureUnits);
            cmd.Parameters.AddWithValue("@lab", labUnits);
            cmd.Parameters.AddWithValue("@total", totalUnits);
            await cmd.ExecuteNonQueryAsync();
            SetFlash($"Subject '{subjectCode.Trim().ToUpperInvariant()}' ({totalUnits:0.0} units) added.");
        }
        catch (MySqlException ex)
        {
            SetFlash($"Unable to add subject: {ex.Message}", true);
        }

        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostAddCurriculumAsync(
        uint academicProgramId,
        string curriculumCode,
        string effectiveAcademicYear,
        ushort versionNumber,
        string? description)
    {
        if (academicProgramId == 0 || string.IsNullOrWhiteSpace(curriculumCode) || string.IsNullOrWhiteSpace(effectiveAcademicYear))
        {
            SetFlash("Program, curriculum code, and effective school year are required.", true);
            return RedirectToPage();
        }

        ulong userId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        try
        {
            await using var conn = await _db.OpenConnectionAsync();
            const string sql = @"
                INSERT INTO curricula
                    (academic_program_id, curriculum_code, effective_academic_year, version_number, description, total_required_units, is_active, created_by)
                VALUES
                    (@progId, @code, @sy, @ver, @desc, 0.0, 1, @uid);
                SELECT LAST_INSERT_ID();";
            await using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@progId", academicProgramId);
            cmd.Parameters.AddWithValue("@code", curriculumCode.Trim().ToUpperInvariant());
            cmd.Parameters.AddWithValue("@sy", effectiveAcademicYear.Trim());
            cmd.Parameters.AddWithValue("@ver", versionNumber);
            cmd.Parameters.AddWithValue("@desc", string.IsNullOrWhiteSpace(description) ? DBNull.Value : description.Trim());
            cmd.Parameters.AddWithValue("@uid", userId);

            uint newId = Convert.ToUInt32(await cmd.ExecuteScalarAsync());
            SetFlash($"Curriculum '{curriculumCode.Trim().ToUpperInvariant()}' (v{versionNumber}) created.");
            return RedirectToPage(new { curriculumId = newId });
        }
        catch (MySqlException ex)
        {
            SetFlash($"Unable to create curriculum version: {ex.Message}", true);
            return RedirectToPage();
        }
    }

    public async Task<IActionResult> OnPostToggleCurriculumStatusAsync(uint id)
    {
        await using var conn = await _db.OpenConnectionAsync();
        const string sql = "UPDATE curricula SET is_active = IF(is_active = 1, 0, 1) WHERE id = @id;";
        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@id", id);
        await cmd.ExecuteNonQueryAsync();

        SetFlash("Curriculum status updated.");
        return RedirectToPage(new { curriculumId = id });
    }

    public async Task<IActionResult> OnPostAddCurriculumSubjectAsync(
        uint curriculumId,
        uint subjectId,
        byte recommendedYearLevel,
        string recommendedSemester,
        bool isElective)
    {
        try
        {
            await using var conn = await _db.OpenConnectionAsync();
            const string insertSql = @"
                INSERT INTO curriculum_subjects
                    (curriculum_id, subject_id, recommended_year_level, recommended_semester, is_elective)
                VALUES
                    (@currId, @subjId, @yr, @sem, @elec);";
            await using (var cmd = new MySqlCommand(insertSql, conn))
            {
                cmd.Parameters.AddWithValue("@currId", curriculumId);
                cmd.Parameters.AddWithValue("@subjId", subjectId);
                cmd.Parameters.AddWithValue("@yr", recommendedYearLevel);
                cmd.Parameters.AddWithValue("@sem", recommendedSemester);
                cmd.Parameters.AddWithValue("@elec", isElective ? 1 : 0);
                await cmd.ExecuteNonQueryAsync();
            }

            await RecalculateCurriculumUnitsAsync(conn, curriculumId);
            SetFlash("Subject assigned to curriculum.");
        }
        catch (MySqlException ex)
        {
            SetFlash($"Unable to assign subject: {ex.Message}", true);
        }

        return RedirectToPage(new { curriculumId });
    }

    public async Task<IActionResult> OnPostRemoveCurriculumSubjectAsync(uint curriculumId, ulong curriculumSubjectId)
    {
        await using var conn = await _db.OpenConnectionAsync();
        const string deleteSql = "DELETE FROM curriculum_subjects WHERE id = @id AND curriculum_id = @currId;";
        await using (var cmd = new MySqlCommand(deleteSql, conn))
        {
            cmd.Parameters.AddWithValue("@id", curriculumSubjectId);
            cmd.Parameters.AddWithValue("@currId", curriculumId);
            await cmd.ExecuteNonQueryAsync();
        }

        await RecalculateCurriculumUnitsAsync(conn, curriculumId);
        SetFlash("Subject removed from curriculum.");
        return RedirectToPage(new { curriculumId });
    }

    public async Task<IActionResult> OnPostAddPrerequisiteAsync(
        uint curriculumId,
        uint subjectId,
        uint prerequisiteSubjectId,
        string requirementType)
    {
        if (subjectId == prerequisiteSubjectId)
        {
            SetFlash("A subject cannot be a prerequisite of itself.", true);
            return RedirectToPage(new { curriculumId });
        }

        try
        {
            await using var conn = await _db.OpenConnectionAsync();
            const string sql = @"
                INSERT INTO subject_prerequisites
                    (curriculum_id, subject_id, prerequisite_subject_id, requirement_type, min_passing_grade)
                VALUES
                    (@currId, @subjId, @prereqId, @reqType, 3.00);";
            await using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@currId", curriculumId);
            cmd.Parameters.AddWithValue("@subjId", subjectId);
            cmd.Parameters.AddWithValue("@prereqId", prerequisiteSubjectId);
            cmd.Parameters.AddWithValue("@reqType", requirementType == "Corequisite" ? "Corequisite" : "Prerequisite");
            await cmd.ExecuteNonQueryAsync();

            SetFlash("Prerequisite rule added to curriculum.");
        }
        catch (MySqlException ex)
        {
            SetFlash($"Unable to add prerequisite: {ex.Message}", true);
        }

        return RedirectToPage(new { curriculumId });
    }

    private static async Task RecalculateCurriculumUnitsAsync(MySqlConnection conn, uint curriculumId)
    {
        const string sql = @"
            UPDATE curricula c
            SET c.total_required_units = COALESCE((
                SELECT SUM(s.total_units)
                FROM curriculum_subjects cs
                INNER JOIN subjects s ON s.id = cs.subject_id
                WHERE cs.curriculum_id = c.id
            ), 0.0)
            WHERE c.id = @currId;";
        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@currId", curriculumId);
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task LoadAllAsync(uint? requestedCurriculumId)
    {
        await using var conn = await _db.OpenConnectionAsync();

        // Departments
        await using (var cmd = new MySqlCommand(
            "SELECT id, department_code, department_name FROM departments WHERE is_active = 1 ORDER BY department_code;", conn))
        await using (var r = await cmd.ExecuteReaderAsync())
        {
            while (await r.ReadAsync())
            {
                Departments.Add(new DepartmentRow
                {
                    Id = r.GetUInt32("id"),
                    DepartmentCode = r.GetString("department_code"),
                    DepartmentName = r.GetString("department_name")
                });
            }
        }

        // Programs
        await using (var cmd = new MySqlCommand(@"
            SELECT ap.id, ap.program_code, ap.program_name, ap.duration_years, d.department_code
            FROM academic_programs ap
            INNER JOIN departments d ON d.id = ap.department_id
            WHERE ap.is_active = 1
            ORDER BY ap.program_code;", conn))
        await using (var r = await cmd.ExecuteReaderAsync())
        {
            while (await r.ReadAsync())
            {
                Programs.Add(new ProgramRow
                {
                    Id = r.GetUInt32("id"),
                    ProgramCode = r.GetString("program_code"),
                    ProgramName = r.GetString("program_name"),
                    DurationYears = r.GetByte("duration_years"),
                    DepartmentCode = r.GetString("department_code")
                });
            }
        }

        // Subjects
        await using (var cmd = new MySqlCommand(@"
            SELECT id, subject_code, subject_title, lecture_units, lab_units, total_units
            FROM subjects
            WHERE is_active = 1
            ORDER BY subject_code;", conn))
        await using (var r = await cmd.ExecuteReaderAsync())
        {
            while (await r.ReadAsync())
            {
                Subjects.Add(new SubjectRow
                {
                    Id = r.GetUInt32("id"),
                    SubjectCode = r.GetString("subject_code"),
                    SubjectTitle = r.GetString("subject_title"),
                    LectureUnits = r.GetDecimal("lecture_units"),
                    LabUnits = r.GetDecimal("lab_units"),
                    TotalUnits = r.GetDecimal("total_units")
                });
            }
        }

        // Curricula
        await using (var cmd = new MySqlCommand(@"
            SELECT c.id, c.curriculum_code, c.effective_academic_year, c.version_number,
                   c.total_required_units, c.is_active, ap.program_code
            FROM curricula c
            INNER JOIN academic_programs ap ON ap.id = c.academic_program_id
            ORDER BY ap.program_code ASC, c.version_number DESC;", conn))
        await using (var r = await cmd.ExecuteReaderAsync())
        {
            while (await r.ReadAsync())
            {
                Curricula.Add(new CurriculumRow
                {
                    Id = r.GetUInt32("id"),
                    CurriculumCode = r.GetString("curriculum_code"),
                    EffectiveAcademicYear = r.GetString("effective_academic_year"),
                    VersionNumber = r.GetUInt16("version_number"),
                    TotalRequiredUnits = r.GetDecimal("total_required_units"),
                    IsActive = r.GetBoolean("is_active"),
                    ProgramCode = r.GetString("program_code")
                });
            }
        }

        if (Curricula.Count > 0)
        {
            SelectedCurriculumId = requestedCurriculumId ?? Curricula[0].Id;
            SelectedCurriculum = Curricula.FirstOrDefault(c => c.Id == SelectedCurriculumId) ?? Curricula[0];
            SelectedCurriculumId = SelectedCurriculum.Id;

            const string csSql = @"
                SELECT cs.id, cs.subject_id, cs.recommended_year_level, cs.recommended_semester, cs.is_elective,
                       s.subject_code, s.subject_title, s.lecture_units, s.lab_units, s.total_units,
                       (
                           SELECT GROUP_CONCAT(CONCAT(ps.subject_code, ' (', sp.requirement_type, ')') SEPARATOR ', ')
                           FROM subject_prerequisites sp
                           INNER JOIN subjects ps ON ps.id = sp.prerequisite_subject_id
                           WHERE sp.curriculum_id = cs.curriculum_id AND sp.subject_id = cs.subject_id
                       ) AS prereq_list
                FROM curriculum_subjects cs
                INNER JOIN subjects s ON s.id = cs.subject_id
                WHERE cs.curriculum_id = @currId
                ORDER BY cs.recommended_year_level ASC,
                         FIELD(cs.recommended_semester, '1st Semester', '2nd Semester', 'Summer'),
                         s.subject_code ASC;";

            await using var cmd = new MySqlCommand(csSql, conn);
            cmd.Parameters.AddWithValue("@currId", SelectedCurriculum.Id);
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                SelectedCurriculumSubjects.Add(new CurriculumSubjectRow
                {
                    Id = r.GetUInt64("id"),
                    SubjectId = r.GetUInt32("subject_id"),
                    RecommendedYearLevel = r.GetByte("recommended_year_level"),
                    RecommendedSemester = r.GetString("recommended_semester"),
                    IsElective = r.GetBoolean("is_elective"),
                    SubjectCode = r.GetString("subject_code"),
                    SubjectTitle = r.GetString("subject_title"),
                    LectureUnits = r.GetDecimal("lecture_units"),
                    LabUnits = r.GetDecimal("lab_units"),
                    TotalUnits = r.GetDecimal("total_units"),
                    PrerequisitesDisplay = r.IsDBNull(r.GetOrdinal("prereq_list")) ? "" : r.GetString("prereq_list")
                });
            }
        }
    }

    private void SetFlash(string message, bool isError = false)
    {
        StatusMessage = message;
        IsError = isError;
    }

    public sealed class DepartmentRow
    {
        public uint Id { get; set; }
        public string DepartmentCode { get; set; } = "";
        public string DepartmentName { get; set; } = "";
    }

    public sealed class ProgramRow
    {
        public uint Id { get; set; }
        public string ProgramCode { get; set; } = "";
        public string ProgramName { get; set; } = "";
        public byte DurationYears { get; set; }
        public string DepartmentCode { get; set; } = "";
    }

    public sealed class SubjectRow
    {
        public uint Id { get; set; }
        public string SubjectCode { get; set; } = "";
        public string SubjectTitle { get; set; } = "";
        public decimal LectureUnits { get; set; }
        public decimal LabUnits { get; set; }
        public decimal TotalUnits { get; set; }
    }

    public sealed class CurriculumRow
    {
        public uint Id { get; set; }
        public string CurriculumCode { get; set; } = "";
        public string EffectiveAcademicYear { get; set; } = "";
        public ushort VersionNumber { get; set; }
        public decimal TotalRequiredUnits { get; set; }
        public bool IsActive { get; set; }
        public string ProgramCode { get; set; } = "";
    }

    public sealed class CurriculumSubjectRow
    {
        public ulong Id { get; set; }
        public uint SubjectId { get; set; }
        public byte RecommendedYearLevel { get; set; }
        public string RecommendedSemester { get; set; } = "";
        public bool IsElective { get; set; }
        public string SubjectCode { get; set; } = "";
        public string SubjectTitle { get; set; } = "";
        public decimal LectureUnits { get; set; }
        public decimal LabUnits { get; set; }
        public decimal TotalUnits { get; set; }
        public string PrerequisitesDisplay { get; set; } = "";
    }
}
