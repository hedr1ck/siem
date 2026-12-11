using System.Data;
using System.Security.Cryptography;
using MySqlConnector;
using siem.Data;
using siem.Models;

namespace siem.Services;

/// <summary>
/// Handles student registration, profiling, student number generation, and secure admission document management.
/// </summary>
public class AdmissionService
{
    private readonly DatabaseHelper _db;
    private readonly AuthService _authService;
    private readonly IWebHostEnvironment _env;

    public AdmissionService(DatabaseHelper db, AuthService authService, IWebHostEnvironment env)
    {
        _db = db;
        _authService = authService;
        _env = env;
    }

    /// <summary>
    /// Returns overview statistics for the Admission Officer portal.
    /// </summary>
    public async Task<AdmissionStats> GetStatsAsync()
    {
        var stats = new AdmissionStats();
        await using var conn = await _db.OpenConnectionAsync();

        const string sql = @"
            SELECT
                (SELECT COUNT(*) FROM students) AS total_students,
                (SELECT COUNT(*) FROM students WHERE classification IN ('Freshman', 'Transferee')) AS new_students,
                (SELECT COUNT(*) FROM student_documents WHERE verification_status = 'Pending') AS pending_docs,
                (SELECT COUNT(*) FROM student_documents WHERE verification_status = 'Verified') AS verified_docs;";

        await using var cmd = new MySqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync();
        if (await reader.ReadAsync())
        {
            stats.TotalStudents = Convert.ToInt32(reader["total_students"]);
            stats.FreshmenAndTransferees = Convert.ToInt32(reader["new_students"]);
            stats.PendingDocuments = Convert.ToInt32(reader["pending_docs"]);
            stats.VerifiedDocuments = Convert.ToInt32(reader["verified_docs"]);
        }

        return stats;
    }

    /// <summary>
    /// Searches and lists students with document verification counts.
    /// </summary>
    public async Task<List<AdmissionStudentRow>> GetStudentsAsync(string? search, string? classification, string? programCode)
    {
        var list = new List<AdmissionStudentRow>();
        await using var conn = await _db.OpenConnectionAsync();

        const string sql = @"
            SELECT
                s.id AS student_id,
                s.student_number,
                CONCAT(u.last_name, ', ', u.first_name) AS full_name,
                u.email,
                ap.program_code,
                c.curriculum_code,
                s.year_level,
                s.classification,
                s.academic_standing,
                s.admission_date,
                COUNT(sd.id) AS total_docs,
                SUM(CASE WHEN sd.verification_status = 'Verified' THEN 1 ELSE 0 END) AS verified_docs,
                SUM(CASE WHEN sd.verification_status = 'Pending' THEN 1 ELSE 0 END) AS pending_docs
            FROM students s
            INNER JOIN users u ON u.id = s.user_id
            INNER JOIN academic_programs ap ON ap.id = s.academic_program_id
            INNER JOIN curricula c ON c.id = s.curriculum_id
            LEFT JOIN student_documents sd ON sd.student_id = s.id
            WHERE (@search = '' OR s.student_number LIKE @pattern OR u.first_name LIKE @pattern OR u.last_name LIKE @pattern OR u.email LIKE @pattern)
              AND (@classification = '' OR s.classification = @classification)
              AND (@program = '' OR ap.program_code = @program)
            GROUP BY
                s.id, s.student_number, u.last_name, u.first_name, u.email,
                ap.program_code, c.curriculum_code, s.year_level,
                s.classification, s.academic_standing, s.admission_date
            ORDER BY s.id DESC;";

        string cleanSearch = (search ?? "").Trim();
        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@search", cleanSearch);
        cmd.Parameters.AddWithValue("@pattern", "%" + cleanSearch + "%");
        cmd.Parameters.AddWithValue("@classification", (classification ?? "").Trim());
        cmd.Parameters.AddWithValue("@program", (programCode ?? "").Trim());

        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(new AdmissionStudentRow
            {
                StudentId = reader.GetUInt64("student_id"),
                StudentNumber = reader.GetString("student_number"),
                FullName = reader.GetString("full_name"),
                Email = reader.GetString("email"),
                ProgramCode = reader.GetString("program_code"),
                CurriculumCode = reader.GetString("curriculum_code"),
                YearLevel = reader.GetByte("year_level"),
                Classification = reader.GetString("classification"),
                AcademicStanding = reader.GetString("academic_standing"),
                AdmissionDate = reader.GetDateTime("admission_date"),
                TotalDocuments = Convert.ToInt32(reader["total_docs"]),
                VerifiedDocuments = Convert.ToInt32(reader["verified_docs"]),
                PendingDocuments = Convert.ToInt32(reader["pending_docs"])
            });
        }

        return list;
    }

    /// <summary>
    /// Lists curricula paired with their parent academic programs for dropdown selection.
    /// </summary>
    public async Task<List<AdmissionCurriculumOption>> GetCurriculumOptionsAsync(bool activeOnly = true)
    {
        var list = new List<AdmissionCurriculumOption>();
        await using var conn = await _db.OpenConnectionAsync();

        string sql = @"
            SELECT c.id AS curriculum_id, ap.id AS program_id, ap.program_code, ap.program_name,
                   c.curriculum_code, c.is_active
            FROM curricula c
            INNER JOIN academic_programs ap ON ap.id = c.academic_program_id
            WHERE ap.is_active = 1 " + (activeOnly ? "AND c.is_active = 1 " : "") + @"
            ORDER BY ap.program_code, c.version_number DESC;";

        await using var cmd = new MySqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(new AdmissionCurriculumOption
            {
                CurriculumId = reader.GetUInt32("curriculum_id"),
                ProgramId = reader.GetUInt32("program_id"),
                ProgramCode = reader.GetString("program_code"),
                ProgramName = reader.GetString("program_name"),
                CurriculumCode = reader.GetString("curriculum_code"),
                IsActive = reader.GetBoolean("is_active")
            });
        }

        return list;
    }

    /// <summary>
    /// Generates the next unique student number in the format `YYYY-NNNNN`.
    /// </summary>
    public async Task<string> GenerateNextStudentNumberAsync()
    {
        await using var conn = await _db.OpenConnectionAsync();
        string yearPrefix = DateTime.Now.Year.ToString() + "-";
        return await GenerateNextStudentNumberInternalAsync(conn, null, yearPrefix);
    }

    /// <summary>
    /// Registers a new student, creates their login account with the `STUDENT` role, and saves their profile atomically.
    /// </summary>
    public async Task<RegisterStudentResult> RegisterStudentAsync(
        AdmissionStudentDetail input,
        string tempPassword,
        ulong officerUserId,
        string? ipAddress)
    {
        if (tempPassword.Length < 8)
        {
            return new RegisterStudentResult { Success = false, Message = "Temporary password must be at least 8 characters." };
        }

        await using var conn = await _db.OpenConnectionAsync();

        // Lookup program ID from selected curriculum so composite FK (curriculum_id, academic_program_id) always matches
        uint? programId = await GetProgramIdForCurriculumAsync(conn, input.CurriculumId);
        if (!programId.HasValue)
        {
            return new RegisterStudentResult { Success = false, Message = "Selected curriculum does not exist." };
        }

        // Check duplicate email
        const string emailCheckSql = "SELECT COUNT(*) FROM users WHERE email = @email;";
        await using (var cmd = new MySqlCommand(emailCheckSql, conn))
        {
            cmd.Parameters.AddWithValue("@email", input.Email.Trim());
            if (Convert.ToInt64(await cmd.ExecuteScalarAsync()) > 0)
            {
                return new RegisterStudentResult { Success = false, Message = "That email address is already registered." };
            }
        }

        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            string yearPrefix = DateTime.Now.Year.ToString() + "-";
            string studentNumber = string.IsNullOrWhiteSpace(input.StudentNumber)
                ? await GenerateNextStudentNumberInternalAsync(conn, tx, yearPrefix)
                : input.StudentNumber.Trim();

            // Verify student number is unique
            const string stuCheckSql = "SELECT COUNT(*) FROM students WHERE student_number = @sn;";
            await using (var snCmd = new MySqlCommand(stuCheckSql, conn, tx))
            {
                snCmd.Parameters.AddWithValue("@sn", studentNumber);
                if (Convert.ToInt64(await snCmd.ExecuteScalarAsync()) > 0)
                {
                    await tx.RollbackAsync();
                    return new RegisterStudentResult { Success = false, Message = $"Student number '{studentNumber}' already exists." };
                }
            }

            ulong newUserId = await _authService.CreateUserAccountInTransactionAsync(
                conn, tx,
                username: studentNumber,
                email: input.Email,
                tempPassword: tempPassword,
                firstName: input.FirstName,
                middleName: input.MiddleName,
                lastName: input.LastName,
                contactNumber: input.ContactNumber,
                roleCode: RoleCodes.Student,
                createdByUserId: officerUserId);

            const string insertStudentSql = @"
                INSERT INTO students
                    (user_id, student_number, academic_program_id, curriculum_id, year_level, classification, academic_standing,
                     date_of_birth, sex, civil_status, nationality, home_address, guardian_name, guardian_contact,
                     previous_school, previous_school_year, admission_date, registered_by_user_id)
                VALUES
                    (@uid, @sn, @progId, @currId, @yr, @class, @standing,
                     @dob, @sex, @civil, @nat, @addr, @gName, @gContact,
                     @prevSchool, @prevYear, @admDate, @regBy);
                SELECT LAST_INSERT_ID();";

            ulong newStudentId;
            await using (var stuCmd = new MySqlCommand(insertStudentSql, conn, tx))
            {
                stuCmd.Parameters.AddWithValue("@uid", newUserId);
                stuCmd.Parameters.AddWithValue("@sn", studentNumber);
                stuCmd.Parameters.AddWithValue("@progId", programId.Value);
                stuCmd.Parameters.AddWithValue("@currId", input.CurriculumId);
                stuCmd.Parameters.AddWithValue("@yr", input.YearLevel);
                stuCmd.Parameters.AddWithValue("@class", input.Classification);
                stuCmd.Parameters.AddWithValue("@standing", input.AcademicStanding);
                stuCmd.Parameters.AddWithValue("@dob", input.DateOfBirth.Date);
                stuCmd.Parameters.AddWithValue("@sex", input.Sex);
                stuCmd.Parameters.AddWithValue("@civil", input.CivilStatus);
                stuCmd.Parameters.AddWithValue("@nat", string.IsNullOrWhiteSpace(input.Nationality) ? "Filipino" : input.Nationality.Trim());
                stuCmd.Parameters.AddWithValue("@addr", input.HomeAddress.Trim());
                stuCmd.Parameters.AddWithValue("@gName", string.IsNullOrWhiteSpace(input.GuardianName) ? DBNull.Value : input.GuardianName.Trim());
                stuCmd.Parameters.AddWithValue("@gContact", string.IsNullOrWhiteSpace(input.GuardianContact) ? DBNull.Value : input.GuardianContact.Trim());
                stuCmd.Parameters.AddWithValue("@prevSchool", string.IsNullOrWhiteSpace(input.PreviousSchool) ? DBNull.Value : input.PreviousSchool.Trim());
                stuCmd.Parameters.AddWithValue("@prevYear", string.IsNullOrWhiteSpace(input.PreviousSchoolYear) ? DBNull.Value : input.PreviousSchoolYear.Trim());
                stuCmd.Parameters.AddWithValue("@admDate", input.AdmissionDate.Date);
                stuCmd.Parameters.AddWithValue("@regBy", officerUserId);
                newStudentId = Convert.ToUInt64(await stuCmd.ExecuteScalarAsync());
            }

            await WriteAuditInternalAsync(conn, tx, officerUserId, "STUDENT_REGISTERED", "students", newStudentId.ToString(), $"Registered {studentNumber}", ipAddress);
            await tx.CommitAsync();

            return new RegisterStudentResult
            {
                Success = true,
                Message = $"Student '{studentNumber}' registered successfully.",
                NewStudentId = newStudentId
            };
        }
        catch (MySqlException ex)
        {
            await tx.RollbackAsync();
            return new RegisterStudentResult { Success = false, Message = $"Registration failed: {ex.Message}" };
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    /// <summary>
    /// Loads a single student profile and their uploaded admission documents.
    /// </summary>
    public async Task<StudentDetailResult> GetStudentDetailAsync(ulong studentId)
    {
        await using var conn = await _db.OpenConnectionAsync();

        const string sql = @"
            SELECT
                s.id AS student_id, s.user_id, s.student_number,
                u.first_name, u.middle_name, u.last_name, u.email, u.contact_number,
                s.academic_program_id, s.curriculum_id, s.year_level, s.classification, s.academic_standing,
                s.date_of_birth, s.sex, s.civil_status, s.nationality, s.home_address,
                s.guardian_name, s.guardian_contact, s.previous_school, s.previous_school_year, s.admission_date
            FROM students s
            INNER JOIN users u ON u.id = s.user_id
            WHERE s.id = @id
            LIMIT 1;";

        AdmissionStudentDetail? detail = null;
        await using (var cmd = new MySqlCommand(sql, conn))
        {
            cmd.Parameters.AddWithValue("@id", studentId);
            await using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                detail = new AdmissionStudentDetail
                {
                    StudentId = reader.GetUInt64("student_id"),
                    UserId = reader.GetUInt64("user_id"),
                    StudentNumber = reader.GetString("student_number"),
                    FirstName = reader.GetString("first_name"),
                    MiddleName = reader.IsDBNull("middle_name") ? null : reader.GetString("middle_name"),
                    LastName = reader.GetString("last_name"),
                    Email = reader.GetString("email"),
                    ContactNumber = reader.IsDBNull("contact_number") ? null : reader.GetString("contact_number"),
                    AcademicProgramId = reader.GetUInt32("academic_program_id"),
                    CurriculumId = reader.GetUInt32("curriculum_id"),
                    YearLevel = reader.GetByte("year_level"),
                    Classification = reader.GetString("classification"),
                    AcademicStanding = reader.GetString("academic_standing"),
                    DateOfBirth = reader.GetDateTime("date_of_birth"),
                    Sex = reader.GetString("sex"),
                    CivilStatus = reader.GetString("civil_status"),
                    Nationality = reader.GetString("nationality"),
                    HomeAddress = reader.GetString("home_address"),
                    GuardianName = reader.IsDBNull("guardian_name") ? null : reader.GetString("guardian_name"),
                    GuardianContact = reader.IsDBNull("guardian_contact") ? null : reader.GetString("guardian_contact"),
                    PreviousSchool = reader.IsDBNull("previous_school") ? null : reader.GetString("previous_school"),
                    PreviousSchoolYear = reader.IsDBNull("previous_school_year") ? null : reader.GetString("previous_school_year"),
                    AdmissionDate = reader.GetDateTime("admission_date")
                };
            }
        }

        var result = new StudentDetailResult();
        result.Student = detail;
        if (detail == null)
        {
            return result;
        }

        const string docsSql = @"
            SELECT
                sd.id, sd.document_type, sd.original_file_name, sd.stored_file_path,
                sd.mime_type, sd.file_size_bytes, sd.verification_status,
                COALESCE(CONCAT(vu.first_name, ' ', vu.last_name), '') AS verified_by_name,
                sd.verified_at, COALESCE(sd.remarks, '') AS remarks, sd.uploaded_at
            FROM student_documents sd
            LEFT JOIN users vu ON vu.id = sd.verified_by_user_id
            WHERE sd.student_id = @sid
            ORDER BY sd.uploaded_at DESC, sd.id DESC;";

        await using (var cmd = new MySqlCommand(docsSql, conn))
        {
            cmd.Parameters.AddWithValue("@sid", studentId);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                result.Documents.Add(new StudentDocumentRow
                {
                    Id = reader.GetUInt64("id"),
                    DocumentType = reader.GetString("document_type"),
                    OriginalFileName = reader.GetString("original_file_name"),
                    StoredFilePath = reader.GetString("stored_file_path"),
                    MimeType = reader.GetString("mime_type"),
                    FileSizeBytes = reader.GetUInt32("file_size_bytes"),
                    VerificationStatus = reader.GetString("verification_status"),
                    VerifiedByName = reader.GetString("verified_by_name"),
                    VerifiedAt = reader.IsDBNull("verified_at") ? null : reader.GetDateTime("verified_at"),
                    Remarks = reader.GetString("remarks"),
                    UploadedAt = reader.GetDateTime("uploaded_at")
                });
            }
        }

        return result;
    }

    /// <summary>
    /// Updates an existing student's personal, contact, academic program/curriculum, and classification details.
    /// </summary>
    public async Task<ServiceResult> UpdateStudentProfileAsync(AdmissionStudentDetail input, ulong officerUserId, string? ipAddress)
    {
        await using var conn = await _db.OpenConnectionAsync();

        uint? programId = await GetProgramIdForCurriculumAsync(conn, input.CurriculumId);
        if (!programId.HasValue)
        {
            return new ServiceResult { Success = false, Message = "Selected curriculum was not found." };
        }

        // Check duplicate email against other users
        const string emailCheckSql = "SELECT COUNT(*) FROM users WHERE email = @email AND id <> @uid;";
        await using (var cmd = new MySqlCommand(emailCheckSql, conn))
        {
            cmd.Parameters.AddWithValue("@email", input.Email.Trim());
            cmd.Parameters.AddWithValue("@uid", input.UserId);
            if (Convert.ToInt64(await cmd.ExecuteScalarAsync()) > 0)
            {
                return new ServiceResult { Success = false, Message = "Another user already uses that email." };
            }
        }

        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            const string updUserSql = @"
                UPDATE users
                SET first_name = @firstName,
                    middle_name = @middleName,
                    last_name = @lastName,
                    email = @email,
                    contact_number = @contact
                WHERE id = @uid;";

            await using (var cmd = new MySqlCommand(updUserSql, conn, tx))
            {
                cmd.Parameters.AddWithValue("@firstName", input.FirstName.Trim());
                cmd.Parameters.AddWithValue("@middleName", string.IsNullOrWhiteSpace(input.MiddleName) ? DBNull.Value : input.MiddleName.Trim());
                cmd.Parameters.AddWithValue("@lastName", input.LastName.Trim());
                cmd.Parameters.AddWithValue("@email", input.Email.Trim());
                cmd.Parameters.AddWithValue("@contact", string.IsNullOrWhiteSpace(input.ContactNumber) ? DBNull.Value : input.ContactNumber.Trim());
                cmd.Parameters.AddWithValue("@uid", input.UserId);
                await cmd.ExecuteNonQueryAsync();
            }

            const string updStuSql = @"
                UPDATE students
                SET academic_program_id = @progId,
                    curriculum_id = @currId,
                    year_level = @yr,
                    classification = @class,
                    academic_standing = @standing,
                    date_of_birth = @dob,
                    sex = @sex,
                    civil_status = @civil,
                    nationality = @nat,
                    home_address = @addr,
                    guardian_name = @gName,
                    guardian_contact = @gContact,
                    previous_school = @prevSchool,
                    previous_school_year = @prevYear
                WHERE id = @sid;";

            await using (var cmd = new MySqlCommand(updStuSql, conn, tx))
            {
                cmd.Parameters.AddWithValue("@progId", programId.Value);
                cmd.Parameters.AddWithValue("@currId", input.CurriculumId);
                cmd.Parameters.AddWithValue("@yr", input.YearLevel);
                cmd.Parameters.AddWithValue("@class", input.Classification);
                cmd.Parameters.AddWithValue("@standing", input.AcademicStanding);
                cmd.Parameters.AddWithValue("@dob", input.DateOfBirth.Date);
                cmd.Parameters.AddWithValue("@sex", input.Sex);
                cmd.Parameters.AddWithValue("@civil", input.CivilStatus);
                cmd.Parameters.AddWithValue("@nat", string.IsNullOrWhiteSpace(input.Nationality) ? "Filipino" : input.Nationality.Trim());
                cmd.Parameters.AddWithValue("@addr", input.HomeAddress.Trim());
                cmd.Parameters.AddWithValue("@gName", string.IsNullOrWhiteSpace(input.GuardianName) ? DBNull.Value : input.GuardianName.Trim());
                cmd.Parameters.AddWithValue("@gContact", string.IsNullOrWhiteSpace(input.GuardianContact) ? DBNull.Value : input.GuardianContact.Trim());
                cmd.Parameters.AddWithValue("@prevSchool", string.IsNullOrWhiteSpace(input.PreviousSchool) ? DBNull.Value : input.PreviousSchool.Trim());
                cmd.Parameters.AddWithValue("@prevYear", string.IsNullOrWhiteSpace(input.PreviousSchoolYear) ? DBNull.Value : input.PreviousSchoolYear.Trim());
                cmd.Parameters.AddWithValue("@sid", input.StudentId);
                await cmd.ExecuteNonQueryAsync();
            }

            await WriteAuditInternalAsync(conn, tx, officerUserId, "STUDENT_UPDATED", "students", input.StudentId.ToString(), $"Updated profile ({input.Classification}, Year {input.YearLevel})", ipAddress);
            await tx.CommitAsync();

            return new ServiceResult { Success = true, Message = "Student profile updated." };
        }
        catch (MySqlException ex)
        {
            await tx.RollbackAsync();
            return new ServiceResult { Success = false, Message = $"Update failed: {ex.Message}" };
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    /// <summary>
    /// Validates file extension, magic bytes, and size limit, then saves an admission document outside webroot.
    /// </summary>
    public async Task<ServiceResult> UploadDocumentAsync(
        ulong studentId,
        string documentType,
        IFormFile? file,
        ulong officerUserId,
        string? ipAddress)
    {
        if (file == null || file.Length == 0)
        {
            return new ServiceResult { Success = false, Message = "Please choose a non-empty file to upload." };
        }

        await using var conn = await _db.OpenConnectionAsync();

        // Read configured max upload size in MB
        int maxMb = await GetMaxUploadMbAsync(conn);
        long maxBytes = maxMb * 1024L * 1024L;
        if (file.Length > maxBytes)
        {
            return new ServiceResult { Success = false, Message = $"File exceeds the maximum allowed size of {maxMb} MB." };
        }

        string ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        string? allowedMime = null;
        if (ext == ".pdf")
        {
            allowedMime = "application/pdf";
        }
        else if (ext == ".jpg" || ext == ".jpeg")
        {
            allowedMime = "image/jpeg";
        }
        else if (ext == ".png")
        {
            allowedMime = "image/png";
        }

        if (allowedMime == null)
        {
            return new ServiceResult { Success = false, Message = "Only PDF, JPG, and PNG files are allowed." };
        }

        // Load student number for folder organization
        string? studentNumber;
        await using (var cmd = new MySqlCommand("SELECT student_number FROM students WHERE id = @sid LIMIT 1;", conn))
        {
            cmd.Parameters.AddWithValue("@sid", studentId);
            var res = await cmd.ExecuteScalarAsync();
            studentNumber = res?.ToString();
        }

        if (string.IsNullOrEmpty(studentNumber))
        {
            return new ServiceResult { Success = false, Message = "Student record not found." };
        }

        byte[] fileBytes;
        await using (var ms = new MemoryStream())
        {
            await file.CopyToAsync(ms);
            fileBytes = ms.ToArray();
        }

        if (!MatchesFileSignature(fileBytes, ext))
        {
            return new ServiceResult { Success = false, Message = "File content does not match the allowed PDF/JPG/PNG format." };
        }

        string sha256 = Convert.ToHexString(SHA256.HashData(fileBytes)).ToLowerInvariant();
        string safeStudentFolder = "";
        foreach (char c in studentNumber)
        {
            if (char.IsLetterOrDigit(c) || c == '-')
            {
                safeStudentFolder += c;
            }
        }
        string storedFileName = Guid.NewGuid().ToString("N") + ext;
        string relativePath = Path.Combine("App_Data", "uploads", "students", safeStudentFolder, storedFileName);
        string fullPath = Path.Combine(_env.ContentRootPath, relativePath);

        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await File.WriteAllBytesAsync(fullPath, fileBytes);

        string safeOriginalName = Path.GetFileName(file.FileName);
        if (safeOriginalName.Length > 250)
        {
            safeOriginalName = safeOriginalName.Substring(0, 250);
        }

        const string insertSql = @"
            INSERT INTO student_documents
                (student_id, document_type, original_file_name, stored_file_path, mime_type, file_size_bytes, sha256_hash, verification_status)
            VALUES
                (@sid, @docType, @origName, @storedPath, @mime, @size, @hash, 'Pending');";

        await using (var cmd = new MySqlCommand(insertSql, conn))
        {
            cmd.Parameters.AddWithValue("@sid", studentId);
            cmd.Parameters.AddWithValue("@docType", documentType);
            cmd.Parameters.AddWithValue("@origName", safeOriginalName);
            cmd.Parameters.AddWithValue("@storedPath", relativePath.Replace('\\', '/'));
            cmd.Parameters.AddWithValue("@mime", allowedMime);
            cmd.Parameters.AddWithValue("@size", (uint)fileBytes.Length);
            cmd.Parameters.AddWithValue("@hash", sha256);
            await cmd.ExecuteNonQueryAsync();
        }

        await WriteAuditInternalAsync(conn, null, officerUserId, "DOCUMENT_UPLOADED", "student_documents", studentId.ToString(), $"Uploaded {documentType} ({safeOriginalName})", ipAddress);
        return new ServiceResult { Success = true, Message = $"Uploaded '{safeOriginalName}'." };
    }

    /// <summary>
    /// Updates the verification status (`Verified` or `Rejected`) for an admission document.
    /// </summary>
    public async Task<ServiceResult> VerifyDocumentAsync(
        ulong documentId,
        ulong studentId,
        string status,
        string? remarks,
        ulong officerUserId,
        string? ipAddress)
    {
        if (status != "Verified" && status != "Rejected")
        {
            return new ServiceResult { Success = false, Message = "Invalid verification status." };
        }

        await using var conn = await _db.OpenConnectionAsync();
        const string sql = @"
            UPDATE student_documents
            SET verification_status = @status,
                verified_by_user_id = @uid,
                verified_at = NOW(),
                remarks = @remarks
            WHERE id = @docId AND student_id = @sid;";

        await using (var cmd = new MySqlCommand(sql, conn))
        {
            cmd.Parameters.AddWithValue("@status", status);
            cmd.Parameters.AddWithValue("@uid", officerUserId);
            cmd.Parameters.AddWithValue("@remarks", string.IsNullOrWhiteSpace(remarks) ? DBNull.Value : remarks.Trim());
            cmd.Parameters.AddWithValue("@docId", documentId);
            cmd.Parameters.AddWithValue("@sid", studentId);
            await cmd.ExecuteNonQueryAsync();
        }

        await WriteAuditInternalAsync(conn, null, officerUserId, "DOCUMENT_" + status.ToUpperInvariant(), "student_documents", documentId.ToString(), $"Status={status}", ipAddress);
        return new ServiceResult { Success = true, Message = $"Document marked as {status}." };
    }

    /// <summary>
    /// Resolves a stored document safely for authorized download (returns null if missing or outside upload root).
    /// </summary>
    public async Task<DocumentDownloadInfo?> GetDocumentForDownloadAsync(ulong documentId, ulong studentId)
    {
        await using var conn = await _db.OpenConnectionAsync();
        const string sql = @"
            SELECT stored_file_path, mime_type, original_file_name
            FROM student_documents
            WHERE id = @docId AND student_id = @sid
            LIMIT 1;";

        string? storedPath = null;
        string? mimeType = null;
        string? originalName = null;

        await using (var cmd = new MySqlCommand(sql, conn))
        {
            cmd.Parameters.AddWithValue("@docId", documentId);
            cmd.Parameters.AddWithValue("@sid", studentId);
            await using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                storedPath = reader.GetString("stored_file_path");
                mimeType = reader.GetString("mime_type");
                originalName = reader.GetString("original_file_name");
            }
        }

        if (string.IsNullOrWhiteSpace(storedPath) || string.IsNullOrWhiteSpace(mimeType) || string.IsNullOrWhiteSpace(originalName))
        {
            return null;
        }

        string uploadsRoot = Path.GetFullPath(Path.Combine(_env.ContentRootPath, "App_Data", "uploads"));
        string fullPath = Path.GetFullPath(Path.Combine(_env.ContentRootPath, storedPath));

        // Guard against path traversal
        if (!fullPath.StartsWith(uploadsRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath))
        {
            return null;
        }

        return new DocumentDownloadInfo
        {
            FullPath = fullPath,
            MimeType = mimeType,
            OriginalFileName = originalName
        };
    }

    /// <summary>
    /// Reads the configured upload limit in megabytes from `system_settings`.
    /// </summary>
    public async Task<int> GetMaxUploadSizeMbAsync()
    {
        await using var conn = await _db.OpenConnectionAsync();
        return await GetMaxUploadMbAsync(conn);
    }

    private static async Task<int> GetMaxUploadMbAsync(MySqlConnection conn)
    {
        const string sql = "SELECT setting_value FROM system_settings WHERE setting_key = 'max_upload_size_mb' LIMIT 1;";
        await using var cmd = new MySqlCommand(sql, conn);
        var val = await cmd.ExecuteScalarAsync();
        return int.TryParse(val?.ToString(), out int mb) && mb > 0 ? mb : 5;
    }

    private static async Task<uint?> GetProgramIdForCurriculumAsync(MySqlConnection conn, uint curriculumId)
    {
        const string sql = "SELECT academic_program_id FROM curricula WHERE id = @cid LIMIT 1;";
        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@cid", curriculumId);
        var res = await cmd.ExecuteScalarAsync();
        return res == null || res == DBNull.Value ? null : Convert.ToUInt32(res);
    }

    private static async Task<string> GenerateNextStudentNumberInternalAsync(MySqlConnection conn, MySqlTransaction? tx, string yearPrefix)
    {
        const string sql = @"
            SELECT MAX(CAST(SUBSTRING_INDEX(student_number, '-', -1) AS UNSIGNED))
            FROM students
            WHERE student_number LIKE @prefix;";

        await using var cmd = new MySqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("@prefix", yearPrefix + "%");
        var res = await cmd.ExecuteScalarAsync();
        long maxSeq = res == null || res == DBNull.Value ? 0 : Convert.ToInt64(res);
        return $"{yearPrefix}{maxSeq + 1:00000}";
    }

    private static bool MatchesFileSignature(byte[] bytes, string ext)
    {
        if (bytes.Length < 4)
        {
            return false;
        }

        if (ext == ".pdf")
        {
            return bytes[0] == 0x25 && bytes[1] == 0x50 && bytes[2] == 0x44 && bytes[3] == 0x46; // %PDF
        }
        else if (ext == ".jpg" || ext == ".jpeg")
        {
            return bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF;
        }
        else if (ext == ".png")
        {
            return bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47;
        }

        return false;
    }

    private static async Task WriteAuditInternalAsync(
        MySqlConnection conn,
        MySqlTransaction? tx,
        ulong officerUserId,
        string action,
        string entity,
        string? entityId,
        string details,
        string? ipAddress)
    {
        const string sql = @"
            INSERT INTO audit_logs (user_id, action, entity_name, entity_id, details, ip_address)
            VALUES (@uid, @action, @entity, @eid, @details, @ip);";

        await using var cmd = new MySqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("@uid", officerUserId);
        cmd.Parameters.AddWithValue("@action", action);
        cmd.Parameters.AddWithValue("@entity", entity);
        cmd.Parameters.AddWithValue("@eid", (object?)entityId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@details", details);
        cmd.Parameters.AddWithValue("@ip", (object?)ipAddress ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }
}
