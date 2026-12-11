using MySqlConnector;
using siem.Data;
using siem.Models;

namespace siem.Services;

public class FacultyService
{
    private readonly DatabaseHelper _db;

    public FacultyService(DatabaseHelper db)
    {
        _db = db;
    }

    private sealed class PolicyRule
    {
        public string GradeCode { get; set; } = string.Empty;
        public decimal? GradePoint { get; set; }
        public decimal? MinPercentage { get; set; }
        public decimal? MaxPercentage { get; set; }
        public string Description { get; set; } = string.Empty;
        public bool IsPassing { get; set; }
    }

    public async Task<List<FacultyOfferingItem>> GetAssignedOfferingsAsync(ulong userId)
    {
        var list = new List<FacultyOfferingItem>();
        await using var conn = await _db.OpenConnectionAsync();

        const string sql = @"
            SELECT
                so.id AS subject_offering_id,
                s.subject_code,
                s.subject_title,
                sec.section_code,
                CONCAT(at.school_year, ' - ', at.semester) AS term_label,
                s.total_units,
                COALESCE(va.enrolled_count, so.enrolled_count) AS enrolled_count,
                COALESCE(va.max_capacity, so.max_capacity) AS max_capacity,
                COALESCE(va.schedule_summary, '') AS schedule_summary
            FROM subject_offerings so
            INNER JOIN faculty_profiles fp ON so.faculty_id = fp.id
            INNER JOIN subjects s ON so.subject_id = s.id
            INNER JOIN sections sec ON so.section_id = sec.id
            INNER JOIN academic_terms at ON so.academic_term_id = at.id
            LEFT JOIN vw_offering_availability va ON va.subject_offering_id = so.id
            WHERE fp.user_id = @userId
            ORDER BY at.id DESC, s.subject_code ASC;";

        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@userId", userId);

        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(new FacultyOfferingItem
            {
                SubjectOfferingId = reader.GetUInt64("subject_offering_id"),
                SubjectCode = reader.GetString("subject_code"),
                SubjectTitle = reader.GetString("subject_title"),
                SectionCode = reader.GetString("section_code"),
                TermLabel = reader.GetString("term_label"),
                TotalUnits = reader.GetDecimal("total_units"),
                EnrolledCount = reader.GetInt32("enrolled_count"),
                MaxCapacity = reader.GetInt32("max_capacity"),
                ScheduleSummary = reader.GetString("schedule_summary")
            });
        }

        return list;
    }

    public async Task<List<FacultyRosterRow>> GetRosterAsync(ulong subjectOfferingId)
    {
        var roster = new List<FacultyRosterRow>();
        await using var conn = await _db.OpenConnectionAsync();

        const string sql = @"
            SELECT
                ei.id AS enrollment_item_id,
                st.student_number,
                CONCAT(u.last_name, ', ', u.first_name, ' ', COALESCE(u.middle_name, '')) AS full_name,
                ei.item_status,
                g.midterm_percentage,
                g.final_term_percentage,
                g.computed_percentage,
                COALESCE(g.final_grade_code, '') AS final_grade_code,
                COALESCE(g.remarks, 'In Progress') AS remarks,
                COALESCE(g.validation_status, 'Draft') AS validation_status
            FROM enrollment_items ei
            INNER JOIN enrollments e ON ei.enrollment_id = e.id
            INNER JOIN students st ON e.student_id = st.id
            INNER JOIN users u ON st.user_id = u.id
            LEFT JOIN grades g ON g.enrollment_item_id = ei.id
            WHERE ei.subject_offering_id = @offeringId
              AND ei.item_status = 'Enrolled'
            ORDER BY u.last_name ASC, u.first_name ASC;";

        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@offeringId", subjectOfferingId);

        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            roster.Add(new FacultyRosterRow
            {
                EnrollmentItemId = reader.GetUInt64("enrollment_item_id"),
                StudentNumber = reader.GetString("student_number"),
                FullName = reader.GetString("full_name").Trim(),
                ItemStatus = reader.GetString("item_status"),
                MidtermPercentage = reader.IsDBNull(reader.GetOrdinal("midterm_percentage"))
                    ? null : reader.GetDecimal("midterm_percentage"),
                FinalTermPercentage = reader.IsDBNull(reader.GetOrdinal("final_term_percentage"))
                    ? null : reader.GetDecimal("final_term_percentage"),
                ComputedPercentage = reader.IsDBNull(reader.GetOrdinal("computed_percentage"))
                    ? null : reader.GetDecimal("computed_percentage"),
                FinalGradeCode = reader.GetString("final_grade_code"),
                Remarks = reader.GetString("remarks"),
                ValidationStatus = reader.GetString("validation_status")
            });
        }

        return roster;
    }

    public async Task<ServiceResult> SaveGradesAsync(
        ulong facultyUserId,
        List<FacultyGradeEntry> entries,
        string mode)
    {
        string targetValidationStatus = mode == "Submitted" ? "Submitted" : "Draft";

        await using var conn = await _db.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();

        try
        {
            // Kunin ang faculty_profiles.id ng naka-login na user
            ulong? facultyId = null;
            const string fpSql = "SELECT id FROM faculty_profiles WHERE user_id = @uid LIMIT 1;";
            await using (var fpCmd = new MySqlCommand(fpSql, conn, tx))
            {
                fpCmd.Parameters.AddWithValue("@uid", facultyUserId);
                var fpObj = await fpCmd.ExecuteScalarAsync();
                if (fpObj != null && fpObj != DBNull.Value)
                {
                    facultyId = Convert.ToUInt64(fpObj);
                }
            }

            if (!facultyId.HasValue)
            {
                await tx.RollbackAsync();
                return new ServiceResult { Success = false, Message = "Faculty profile not found for this account." };
            }
            ulong activeFacultyId = facultyId.Value;

            // Kunin ang active grading policies
            var policies = new List<PolicyRule>();
            const string polSql = @"
                SELECT grade_code, grade_point, min_percentage, max_percentage, description, is_passing
                FROM grading_policies
                WHERE is_active = 1;";
            await using (var polCmd = new MySqlCommand(polSql, conn, tx))
            await using (var polReader = await polCmd.ExecuteReaderAsync())
            {
                while (await polReader.ReadAsync())
                {
                    policies.Add(new PolicyRule
                    {
                        GradeCode = polReader.GetString("grade_code").Trim().ToUpperInvariant(),
                        GradePoint = polReader.IsDBNull(polReader.GetOrdinal("grade_point"))
                            ? null : polReader.GetDecimal("grade_point"),
                        MinPercentage = polReader.IsDBNull(polReader.GetOrdinal("min_percentage"))
                            ? null : polReader.GetDecimal("min_percentage"),
                        MaxPercentage = polReader.IsDBNull(polReader.GetOrdinal("max_percentage"))
                            ? null : polReader.GetDecimal("max_percentage"),
                        Description = polReader.GetString("description"),
                        IsPassing = polReader.GetBoolean("is_passing")
                    });
                }
            }

            var policyByCode = new Dictionary<string, PolicyRule>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in policies)
            {
                policyByCode[p.GradeCode] = p;
            }

            foreach (var entry in entries)
            {
                string code = (entry.FinalGradeCode ?? string.Empty).Trim().ToUpperInvariant();
                decimal? computedPct = null;

                if (entry.MidtermPercentage.HasValue && entry.FinalTermPercentage.HasValue)
                {
                    computedPct = Math.Round((entry.MidtermPercentage.Value + entry.FinalTermPercentage.Value) / 2m, 2);
                    if (string.IsNullOrEmpty(code))
                    {
                        foreach (var p in policies)
                        {
                            if (p.MinPercentage.HasValue && p.MaxPercentage.HasValue &&
                                computedPct.Value >= p.MinPercentage.Value &&
                                computedPct.Value <= p.MaxPercentage.Value)
                            {
                                code = p.GradeCode;
                                break;
                            }
                        }
                    }
                }

                if (string.IsNullOrEmpty(code) && !entry.MidtermPercentage.HasValue && !entry.FinalTermPercentage.HasValue)
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(code) && policyByCode.Count > 0 && !policyByCode.ContainsKey(code))
                {
                    await tx.RollbackAsync();
                    return new ServiceResult { Success = false, Message = $"Invalid grade code '{code}' base sa grading_policies." };
                }

                // Verify that this enrollment item belongs to a subject offering assigned to this faculty
                const string ownerSql = @"
                    SELECT COUNT(*)
                    FROM enrollment_items ei
                    INNER JOIN subject_offerings so ON so.id = ei.subject_offering_id
                    WHERE ei.id = @itemId AND so.faculty_id = @facId;";
                await using (var ownCmd = new MySqlCommand(ownerSql, conn, tx))
                {
                    ownCmd.Parameters.AddWithValue("@itemId", entry.EnrollmentItemId);
                    ownCmd.Parameters.AddWithValue("@facId", activeFacultyId);
                    if (Convert.ToInt64(await ownCmd.ExecuteScalarAsync()) == 0)
                    {
                        await tx.RollbackAsync();
                        return new ServiceResult { Success = false, Message = "You are not authorized to encode grades for one or more selected students." };
                    }
                }

                decimal? gradePoint = (!string.IsNullOrEmpty(code) && policyByCode.TryGetValue(code, out var rule))
                    ? rule.GradePoint
                    : null;

                string remarks = MapRemarks(code, policyByCode.TryGetValue(code, out var r) && r.IsPassing);

                // Check existing grade & validation status
                ulong? existingGradeId = null;
                string? oldGradeCode = null;
                string? oldRemarks = null;
                string? currentValidation = null;

                const string checkGradeSql = @"
                    SELECT id, final_grade_code, remarks, validation_status
                    FROM grades
                    WHERE enrollment_item_id = @itemId
                    LIMIT 1;";
                await using (var chkCmd = new MySqlCommand(checkGradeSql, conn, tx))
                {
                    chkCmd.Parameters.AddWithValue("@itemId", entry.EnrollmentItemId);
                    await using var chkReader = await chkCmd.ExecuteReaderAsync();
                    if (await chkReader.ReadAsync())
                    {
                        existingGradeId = chkReader.GetUInt64("id");
                        oldGradeCode = chkReader.IsDBNull(chkReader.GetOrdinal("final_grade_code"))
                            ? null : chkReader.GetString("final_grade_code");
                        oldRemarks = chkReader.IsDBNull(chkReader.GetOrdinal("remarks"))
                            ? null : chkReader.GetString("remarks");
                        currentValidation = chkReader.IsDBNull(chkReader.GetOrdinal("validation_status"))
                            ? null : chkReader.GetString("validation_status");
                    }
                }

                // Huwag galawin ang grades na na-validate o na-lock na ng Registrar
                if (currentValidation == "Validated" || currentValidation == "Locked")
                {
                    continue;
                }

                const string upsertSql = @"
                    INSERT INTO grades
                        (enrollment_item_id, midterm_percentage, final_term_percentage, computed_percentage,
                         final_grade_code, grade_point, remarks, validation_status, encoded_by_faculty_id, encoded_at)
                    VALUES
                        (@itemId, @midPct, @finPct, @compPct,
                         @gradeCode, @gradePoint, @remarks, @valStatus, @facId, NOW())
                    ON DUPLICATE KEY UPDATE
                        midterm_percentage = VALUES(midterm_percentage),
                        final_term_percentage = VALUES(final_term_percentage),
                        computed_percentage = VALUES(computed_percentage),
                        final_grade_code = VALUES(final_grade_code),
                        grade_point = VALUES(grade_point),
                        remarks = VALUES(remarks),
                        validation_status = VALUES(validation_status),
                        encoded_by_faculty_id = VALUES(encoded_by_faculty_id),
                        encoded_at = NOW();";

                await using (var saveCmd = new MySqlCommand(upsertSql, conn, tx))
                {
                    saveCmd.Parameters.AddWithValue("@itemId", entry.EnrollmentItemId);
                    saveCmd.Parameters.AddWithValue("@midPct", (object?)entry.MidtermPercentage ?? DBNull.Value);
                    saveCmd.Parameters.AddWithValue("@finPct", (object?)entry.FinalTermPercentage ?? DBNull.Value);
                    saveCmd.Parameters.AddWithValue("@compPct", (object?)computedPct ?? DBNull.Value);
                    saveCmd.Parameters.AddWithValue("@gradeCode", string.IsNullOrEmpty(code) ? DBNull.Value : code);
                    saveCmd.Parameters.AddWithValue("@gradePoint", (object?)gradePoint ?? DBNull.Value);
                    saveCmd.Parameters.AddWithValue("@remarks", remarks);
                    saveCmd.Parameters.AddWithValue("@valStatus", targetValidationStatus);
                    saveCmd.Parameters.AddWithValue("@facId", (object?)facultyId ?? DBNull.Value);
                    await saveCmd.ExecuteNonQueryAsync();
                }

                // Kunin ang grade_id para sa grade_audit_logs
                ulong gradeId = existingGradeId ?? 0;
                if (gradeId == 0)
                {
                    const string getIdSql = "SELECT id FROM grades WHERE enrollment_item_id = @itemId LIMIT 1;";
                    await using var idCmd = new MySqlCommand(getIdSql, conn, tx);
                    idCmd.Parameters.AddWithValue("@itemId", entry.EnrollmentItemId);
                    var idObj = await idCmd.ExecuteScalarAsync();
                    if (idObj != null && idObj != DBNull.Value)
                        gradeId = Convert.ToUInt64(idObj);
                }

                bool gradeChanged = !string.Equals(oldGradeCode ?? string.Empty, code, StringComparison.OrdinalIgnoreCase);
                bool remarksChanged = !string.Equals(oldRemarks ?? string.Empty, remarks, StringComparison.OrdinalIgnoreCase);

                if (gradeId > 0 && (gradeChanged || remarksChanged))
                {
                    const string auditSql = @"
                        INSERT INTO grade_audit_logs
                            (grade_id, old_grade_code, new_grade_code, old_remarks, new_remarks, change_reason, changed_by_user_id)
                        VALUES
                            (@gradeId, @oldCode, @newCode, @oldRemarks, @newRemarks, @reason, @changedBy);";

                    await using var auditCmd = new MySqlCommand(auditSql, conn, tx);
                    auditCmd.Parameters.AddWithValue("@gradeId", gradeId);
                    auditCmd.Parameters.AddWithValue("@oldCode", string.IsNullOrEmpty(oldGradeCode) ? DBNull.Value : oldGradeCode);
                    auditCmd.Parameters.AddWithValue("@newCode", string.IsNullOrEmpty(code) ? DBNull.Value : code);
                    auditCmd.Parameters.AddWithValue("@oldRemarks", string.IsNullOrEmpty(oldRemarks) ? DBNull.Value : oldRemarks);
                    auditCmd.Parameters.AddWithValue("@newRemarks", remarks);
                    auditCmd.Parameters.AddWithValue("@reason", $"Faculty grade save ({targetValidationStatus})");
                    auditCmd.Parameters.AddWithValue("@changedBy", facultyUserId);
                    await auditCmd.ExecuteNonQueryAsync();
                }
            }

            await tx.CommitAsync();
            return new ServiceResult
            {
                Success = true,
                Message = targetValidationStatus == "Submitted"
                    ? "Grades have been submitted to the Registrar for validation."
                    : "Grades have been saved as Draft."
            };
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            return new ServiceResult { Success = false, Message = $"An error occurred while saving grades: {ex.Message}" };
        }
    }

    private static string MapRemarks(string code, bool isPassing)
    {
        string upper = code.ToUpperInvariant();
        if (upper == "INC") return "INC";
        if (upper == "DRP") return "DRP";
        if (upper == "W") return "W";
        if (upper == "5.00") return "Failed";
        if (upper == "") return "In Progress";
        if (isPassing) return "Passed";
        return "Failed";
    }
}