using System.Data;
using MySqlConnector;
using siem.Data;
using siem.Models;

namespace siem.Services;

/// <summary>
/// Handles student online enrollment (prerequisites, capacity, max units, schedule conflicts) and academic records.
/// </summary>
public class StudentService
{
    private readonly DatabaseHelper _db;

    public StudentService(DatabaseHelper db)
    {
        _db = db;
    }

    /// <summary>
    /// Loads the student's profile, current term enrollment, and eligible subject offerings.
    /// </summary>
    public async Task<StudentEnrollmentPageData> GetEnrollmentPageDataAsync(ulong userId)
    {
        var pageData = new StudentEnrollmentPageData();
        await using var conn = await _db.OpenConnectionAsync();

        var profile = await LoadProfileByUserIdAsync(conn, userId);
        pageData.Profile = profile;
        if (profile == null)
        {
            return pageData;
        }

        var term = await LoadCurrentTermAsync(conn);
        if (term == null)
        {
            return pageData;
        }

        var enrollment = await LoadEnrollmentSummaryAsync(conn, profile.StudentId, term);
        var passedSubjectIds = await LoadPassedSubjectIdsAsync(conn, profile.StudentId);
        var enrolledSubjectIds = await LoadCurrentEnrolledSubjectIdsAsync(conn, enrollment.EnrollmentId);
        var currentSchedules = await LoadEnrolledSchedulesAsync(conn, enrollment.EnrollmentId);
        var allTermSchedules = await LoadTermOfferingSchedulesAsync(conn, term.TermId);
        var prereqsBySubject = await LoadCurriculumPrerequisitesAsync(conn, profile.CurriculumId);

        pageData.Enrollment = enrollment;
        pageData.Offerings = await LoadAvailableOfferingsAsync(
            conn,
            profile,
            enrollment,
            passedSubjectIds,
            enrolledSubjectIds,
            currentSchedules,
            allTermSchedules,
            prereqsBySubject);

        return pageData;
    }

    /// <summary>
    /// Enrolls a student into an offering inside a transaction with row locking, prerequisite, unit limit, and conflict checks.
    /// </summary>
    public async Task<ServiceResult> EnrollInOfferingAsync(ulong userId, ulong offeringId, string? ipAddress)
    {
        await using var conn = await _db.OpenConnectionAsync();
        var profile = await LoadProfileByUserIdAsync(conn, userId);
        if (profile == null)
        {
            return new ServiceResult { Success = false, Message = "Student profile not found." };
        }

        if (profile.AcademicStanding == "Dismissed" || profile.AcademicStanding == "Graduated")
        {
            return new ServiceResult { Success = false, Message = $"Enrollment is not allowed for '{profile.AcademicStanding}' standing." };
        }

        var term = await LoadCurrentTermAsync(conn);
        if (term == null || !term.IsEnrollmentOpen)
        {
            return new ServiceResult { Success = false, Message = "Online enrollment is currently closed." };
        }

        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            // 1. Lock the offering row to prevent race conditions on the last slot
            const string lockOfferingSql = @"
                SELECT so.id, so.academic_term_id, so.subject_id, so.max_capacity, so.enrolled_count, so.status,
                       subj.subject_code, subj.total_units
                FROM subject_offerings so
                INNER JOIN subjects subj ON subj.id = so.subject_id
                WHERE so.id = @offeringId
                FOR UPDATE;";

            uint offeringTermId;
            uint subjectId;
            ushort maxCapacity;
            ushort enrolledCount;
            string offeringStatus;
            string subjectCode;
            decimal subjectUnits;

            await using (var cmd = new MySqlCommand(lockOfferingSql, conn, tx))
            {
                cmd.Parameters.AddWithValue("@offeringId", offeringId);
                await using var reader = await cmd.ExecuteReaderAsync();
                if (!await reader.ReadAsync())
                {
                    await tx.RollbackAsync();
                    return new ServiceResult { Success = false, Message = "Subject offering not found." };
                }

                offeringTermId = reader.GetUInt32("academic_term_id");
                subjectId = reader.GetUInt32("subject_id");
                maxCapacity = reader.GetUInt16("max_capacity");
                enrolledCount = reader.GetUInt16("enrolled_count");
                offeringStatus = reader.GetString("status");
                subjectCode = reader.GetString("subject_code");
                subjectUnits = reader.GetDecimal("total_units");
            }

            if (offeringTermId != term.TermId)
            {
                await tx.RollbackAsync();
                return new ServiceResult { Success = false, Message = "Offering does not belong to the active term." };
            }

            if (offeringStatus != "Open" || enrolledCount >= maxCapacity)
            {
                await tx.RollbackAsync();
                return new ServiceResult { Success = false, Message = $"{subjectCode} section is already full or closed." };
            }

            // 2. Verify subject is part of the student's curriculum
            const string currCheckSql = "SELECT COUNT(*) FROM curriculum_subjects WHERE curriculum_id = @cid AND subject_id = @sid;";
            await using (var currCmd = new MySqlCommand(currCheckSql, conn, tx))
            {
                currCmd.Parameters.AddWithValue("@cid", profile.CurriculumId);
                currCmd.Parameters.AddWithValue("@sid", subjectId);
                if (Convert.ToInt64(await currCmd.ExecuteScalarAsync()) == 0)
                {
                    await tx.RollbackAsync();
                    return new ServiceResult { Success = false, Message = $"{subjectCode} is not in your curriculum ({profile.CurriculumCode})." };
                }
            }

            // 3. Check if already passed previously
            const string passedCheckSql = @"
                SELECT COUNT(*)
                FROM enrollments e
                INNER JOIN enrollment_items ei ON ei.enrollment_id = e.id
                INNER JOIN grades g ON g.enrollment_item_id = ei.id
                WHERE e.student_id = @studentId
                  AND ei.subject_id = @subjectId
                  AND g.remarks = 'Passed'
                  AND g.validation_status IN ('Validated', 'Locked');";

            await using (var passCmd = new MySqlCommand(passedCheckSql, conn, tx))
            {
                passCmd.Parameters.AddWithValue("@studentId", profile.StudentId);
                passCmd.Parameters.AddWithValue("@subjectId", subjectId);
                if (Convert.ToInt64(await passCmd.ExecuteScalarAsync()) > 0)
                {
                    await tx.RollbackAsync();
                    return new ServiceResult { Success = false, Message = $"You have already passed {subjectCode}." };
                }
            }

            // 4. Check unmet prerequisites under the student's curriculum
            const string prereqCheckSql = @"
                SELECT req.subject_code
                FROM subject_prerequisites sp
                INNER JOIN subjects req ON req.id = sp.prerequisite_subject_id
                WHERE sp.curriculum_id = @cid
                  AND sp.subject_id = @sid
                  AND sp.requirement_type = 'Prerequisite'
                  AND NOT EXISTS (
                    SELECT 1
                    FROM enrollments e
                    INNER JOIN enrollment_items ei ON ei.enrollment_id = e.id
                    INNER JOIN grades g ON g.enrollment_item_id = ei.id
                    WHERE e.student_id = @studentId
                      AND ei.subject_id = sp.prerequisite_subject_id
                      AND g.remarks = 'Passed'
                      AND g.validation_status IN ('Validated', 'Locked')
                      AND g.grade_point <= sp.min_passing_grade
                  );";

            var missingPrereqs = new List<string>();
            await using (var preCmd = new MySqlCommand(prereqCheckSql, conn, tx))
            {
                preCmd.Parameters.AddWithValue("@cid", profile.CurriculumId);
                preCmd.Parameters.AddWithValue("@sid", subjectId);
                preCmd.Parameters.AddWithValue("@studentId", profile.StudentId);
                await using var reader = await preCmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    missingPrereqs.Add(reader.GetString("subject_code"));
                }
            }

            if (missingPrereqs.Count > 0)
            {
                await tx.RollbackAsync();
                return new ServiceResult
                {
                    Success = false,
                    Message = $"Missing prerequisite(s) for {subjectCode}: {string.Join(", ", missingPrereqs)}."
                };
            }

            // 5. Lock or create the student's enrollment header for this term
            ulong enrollmentId;
            decimal maxAllowedUnits;
            decimal totalUnits;

            const string lockEnrSql = @"
                SELECT id, max_allowed_units, total_enrolled_units
                FROM enrollments
                WHERE student_id = @studentId AND academic_term_id = @termId
                FOR UPDATE;";

            bool hasEnrollment = false;
            enrollmentId = 0;
            maxAllowedUnits = term.MaxAllowedUnits;
            totalUnits = 0m;

            await using (var enrCmd = new MySqlCommand(lockEnrSql, conn, tx))
            {
                enrCmd.Parameters.AddWithValue("@studentId", profile.StudentId);
                enrCmd.Parameters.AddWithValue("@termId", term.TermId);
                await using var reader = await enrCmd.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    hasEnrollment = true;
                    enrollmentId = reader.GetUInt64("id");
                    maxAllowedUnits = reader.GetDecimal("max_allowed_units");
                    totalUnits = reader.GetDecimal("total_enrolled_units");
                }
            }

            if (!hasEnrollment)
            {
                string reference = $"ENR-{term.SchoolYear.Substring(0, 4)}-{term.TermId}-{profile.StudentId:00000}";
                const string createEnrSql = @"
                    INSERT INTO enrollments
                        (enrollment_reference, student_id, academic_term_id, curriculum_id, year_level_snapshot, max_allowed_units, total_enrolled_units, status, submitted_at)
                    VALUES
                        (@ref, @studentId, @termId, @cid, @yr, @maxUnits, 0.0, 'Enrolled', NOW());
                    SELECT LAST_INSERT_ID();";

                await using var createCmd = new MySqlCommand(createEnrSql, conn, tx);
                createCmd.Parameters.AddWithValue("@ref", reference);
                createCmd.Parameters.AddWithValue("@studentId", profile.StudentId);
                createCmd.Parameters.AddWithValue("@termId", term.TermId);
                createCmd.Parameters.AddWithValue("@cid", profile.CurriculumId);
                createCmd.Parameters.AddWithValue("@yr", profile.YearLevel);
                createCmd.Parameters.AddWithValue("@maxUnits", maxAllowedUnits);
                enrollmentId = Convert.ToUInt64(await createCmd.ExecuteScalarAsync());
            }

            // 6. Check duplicate subject in this enrollment
            const string dupSubjSql = "SELECT COUNT(*) FROM enrollment_items WHERE enrollment_id = @eid AND subject_id = @sid;";
            await using (var dupCmd = new MySqlCommand(dupSubjSql, conn, tx))
            {
                dupCmd.Parameters.AddWithValue("@eid", enrollmentId);
                dupCmd.Parameters.AddWithValue("@sid", subjectId);
                if (Convert.ToInt64(await dupCmd.ExecuteScalarAsync()) > 0)
                {
                    await tx.RollbackAsync();
                    return new ServiceResult { Success = false, Message = $"You are already enrolled in {subjectCode} this term." };
                }
            }

            // 7. Check max units
            if (totalUnits + subjectUnits > maxAllowedUnits)
            {
                await tx.RollbackAsync();
                return new ServiceResult
                {
                    Success = false,
                    Message = $"Adding {subjectCode} ({subjectUnits:0.0} units) exceeds your {maxAllowedUnits:0.0}-unit limit."
                };
            }

            // 8. Check schedule conflict with already enrolled subjects
            const string conflictSql = @"
                SELECT subj.subject_code, new_os.day_of_week
                FROM offering_schedules new_os
                INNER JOIN offering_schedules old_os ON old_os.day_of_week = new_os.day_of_week
                    AND old_os.start_time < new_os.end_time
                    AND old_os.end_time > new_os.start_time
                INNER JOIN enrollment_items ei ON ei.subject_offering_id = old_os.subject_offering_id
                    AND ei.enrollment_id = @eid
                    AND ei.item_status = 'Enrolled'
                INNER JOIN subjects subj ON subj.id = ei.subject_id
                WHERE new_os.subject_offering_id = @offeringId
                LIMIT 1;";

            await using (var confCmd = new MySqlCommand(conflictSql, conn, tx))
            {
                confCmd.Parameters.AddWithValue("@eid", enrollmentId);
                confCmd.Parameters.AddWithValue("@offeringId", offeringId);
                await using var reader = await confCmd.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    string conflictCode = reader.GetString("subject_code");
                    string day = reader.GetString("day_of_week");
                    await tx.RollbackAsync();
                    return new ServiceResult
                    {
                        Success = false,
                        Message = $"Schedule conflict on {day} with {conflictCode}."
                    };
                }
            }

            // 9. Insert enrollment item, update total units, and increment offering seat count
            const string insertItemSql = @"
                INSERT INTO enrollment_items (enrollment_id, subject_offering_id, subject_id, units_snapshot, item_status)
                VALUES (@eid, @oid, @sid, @units, 'Enrolled');";

            await using (var itemCmd = new MySqlCommand(insertItemSql, conn, tx))
            {
                itemCmd.Parameters.AddWithValue("@eid", enrollmentId);
                itemCmd.Parameters.AddWithValue("@oid", offeringId);
                itemCmd.Parameters.AddWithValue("@sid", subjectId);
                itemCmd.Parameters.AddWithValue("@units", subjectUnits);
                await itemCmd.ExecuteNonQueryAsync();
            }

            const string updateEnrSql = @"
                UPDATE enrollments
                SET total_enrolled_units = total_enrolled_units + @units,
                    status = 'Enrolled',
                    submitted_at = COALESCE(submitted_at, NOW())
                WHERE id = @eid;";

            await using (var updEnrCmd = new MySqlCommand(updateEnrSql, conn, tx))
            {
                updEnrCmd.Parameters.AddWithValue("@units", subjectUnits);
                updEnrCmd.Parameters.AddWithValue("@eid", enrollmentId);
                await updEnrCmd.ExecuteNonQueryAsync();
            }

            const string updateOffSql = @"
                UPDATE subject_offerings
                SET enrolled_count = enrolled_count + 1,
                    status = CASE WHEN enrolled_count + 1 >= max_capacity THEN 'Full' ELSE status END
                WHERE id = @oid;";

            await using (var updOffCmd = new MySqlCommand(updateOffSql, conn, tx))
            {
                updOffCmd.Parameters.AddWithValue("@oid", offeringId);
                await updOffCmd.ExecuteNonQueryAsync();
            }

            await WriteStudentAuditAsync(conn, tx, userId, "STUDENT_ENROLLED_SUBJECT", "enrollment_items", offeringId.ToString(), $"Enrolled in {subjectCode}", ipAddress);
            await tx.CommitAsync();

            return new ServiceResult { Success = true, Message = $"Enrolled in {subjectCode}." };
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    /// <summary>
    /// Drops a subject from the student's current enrollment if the term is still open and no grade is recorded yet.
    /// </summary>
    public async Task<ServiceResult> DropEnrolledSubjectAsync(ulong userId, ulong enrollmentItemId, string? ipAddress)
    {
        await using var conn = await _db.OpenConnectionAsync();
        var profile = await LoadProfileByUserIdAsync(conn, userId);
        if (profile == null)
        {
            return new ServiceResult { Success = false, Message = "Student profile not found." };
        }

        var term = await LoadCurrentTermAsync(conn);
        if (term == null || !term.IsEnrollmentOpen)
        {
            return new ServiceResult { Success = false, Message = "Dropping is only allowed during the enrollment period." };
        }

        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            const string itemSql = @"
                SELECT ei.id, ei.enrollment_id, ei.subject_offering_id, ei.units_snapshot, subj.subject_code,
                       (SELECT COUNT(*) FROM grades g WHERE g.enrollment_item_id = ei.id) AS grade_count
                FROM enrollment_items ei
                INNER JOIN enrollments e ON e.id = ei.enrollment_id
                INNER JOIN subjects subj ON subj.id = ei.subject_id
                WHERE ei.id = @itemId
                  AND e.student_id = @studentId
                  AND e.academic_term_id = @termId
                FOR UPDATE;";

            ulong enrollmentId;
            ulong offeringId;
            decimal units;
            string subjectCode;
            long gradeCount;

            await using (var cmd = new MySqlCommand(itemSql, conn, tx))
            {
                cmd.Parameters.AddWithValue("@itemId", enrollmentItemId);
                cmd.Parameters.AddWithValue("@studentId", profile.StudentId);
                cmd.Parameters.AddWithValue("@termId", term.TermId);
                await using var reader = await cmd.ExecuteReaderAsync();
                if (!await reader.ReadAsync())
                {
                    await tx.RollbackAsync();
                    return new ServiceResult { Success = false, Message = "Enrolled subject not found." };
                }

                enrollmentId = reader.GetUInt64("enrollment_id");
                offeringId = reader.GetUInt64("subject_offering_id");
                units = reader.GetDecimal("units_snapshot");
                subjectCode = reader.GetString("subject_code");
                gradeCount = Convert.ToInt64(reader["grade_count"]);
            }

            if (gradeCount > 0)
            {
                await tx.RollbackAsync();
                return new ServiceResult { Success = false, Message = $"Cannot drop {subjectCode} because a grade record already exists." };
            }

            const string deleteSql = "DELETE FROM enrollment_items WHERE id = @itemId;";
            await using (var delCmd = new MySqlCommand(deleteSql, conn, tx))
            {
                delCmd.Parameters.AddWithValue("@itemId", enrollmentItemId);
                await delCmd.ExecuteNonQueryAsync();
            }

            const string updEnrSql = @"
                UPDATE enrollments
                SET total_enrolled_units = GREATEST(0, total_enrolled_units - @units)
                WHERE id = @eid;";

            await using (var enrCmd = new MySqlCommand(updEnrSql, conn, tx))
            {
                enrCmd.Parameters.AddWithValue("@units", units);
                enrCmd.Parameters.AddWithValue("@eid", enrollmentId);
                await enrCmd.ExecuteNonQueryAsync();
            }

            const string updOffSql = @"
                UPDATE subject_offerings
                SET enrolled_count = GREATEST(0, enrolled_count - 1),
                    status = CASE WHEN status = 'Full' AND (enrolled_count - 1) < max_capacity THEN 'Open' ELSE status END
                WHERE id = @oid;";

            await using (var offCmd = new MySqlCommand(updOffSql, conn, tx))
            {
                offCmd.Parameters.AddWithValue("@oid", offeringId);
                await offCmd.ExecuteNonQueryAsync();
            }

            await WriteStudentAuditAsync(conn, tx, userId, "STUDENT_DROPPED_SUBJECT", "enrollment_items", enrollmentItemId.ToString(), $"Dropped {subjectCode}", ipAddress);
            await tx.CommitAsync();

            return new ServiceResult { Success = true, Message = $"Removed {subjectCode} from your schedule." };
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    /// <summary>
    /// Loads all academic grades grouped by term along with term and cumulative GWA.
    /// </summary>
    public async Task<StudentGradesPageData?> GetGradesPageDataAsync(ulong userId)
    {
        await using var conn = await _db.OpenConnectionAsync();
        var profile = await LoadProfileByUserIdAsync(conn, userId);
        if (profile == null)
        {
            return null;
        }

        var pageData = new StudentGradesPageData { Profile = profile };

        // Cumulative GWA from view
        const string cumSql = "SELECT total_units_earned, cumulative_gwa FROM vw_student_cumulative_gwa WHERE student_id = @sid LIMIT 1;";
        await using (var cmd = new MySqlCommand(cumSql, conn))
        {
            cmd.Parameters.AddWithValue("@sid", profile.StudentId);
            await using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                pageData.TotalUnitsEarned = reader.IsDBNull("total_units_earned") ? 0m : reader.GetDecimal("total_units_earned");
                pageData.CumulativeGwa = reader.IsDBNull("cumulative_gwa") ? null : reader.GetDecimal("cumulative_gwa");
            }
        }

        // Term headers from view
        const string termGwaSql = @"
            SELECT school_year, semester, units_attempted, units_earned, term_gwa
            FROM vw_student_term_gwa
            WHERE student_id = @sid
            ORDER BY school_year DESC, FIELD(semester, 'Summer', '2nd Semester', '1st Semester');";

        var termLookup = new Dictionary<string, StudentTermGradesGroup>();
        await using (var cmd = new MySqlCommand(termGwaSql, conn))
        {
            cmd.Parameters.AddWithValue("@sid", profile.StudentId);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                string sy = reader.GetString("school_year");
                string sem = reader.GetString("semester");
                var group = new StudentTermGradesGroup
                {
                    SchoolYear = sy,
                    Semester = sem,
                    UnitsAttempted = reader.IsDBNull("units_attempted") ? 0m : reader.GetDecimal("units_attempted"),
                    UnitsEarned = reader.IsDBNull("units_earned") ? 0m : reader.GetDecimal("units_earned"),
                    TermGwa = reader.IsDBNull("term_gwa") ? null : reader.GetDecimal("term_gwa")
                };
                pageData.Terms.Add(group);
                termLookup[sy + "|" + sem] = group;
            }
        }

        // Subject grades (hide unvalidated draft grades from student view)
        const string gradesSql = @"
            SELECT
                term.school_year,
                term.semester,
                subj.subject_code,
                subj.subject_title,
                ei.units_snapshot,
                CASE WHEN g.validation_status IN ('Validated', 'Locked') THEN COALESCE(g.final_grade_code, '-') ELSE 'Pending' END AS display_grade,
                CASE WHEN g.validation_status IN ('Validated', 'Locked') THEN COALESCE(g.remarks, 'In Progress') ELSE 'In Progress' END AS display_remarks,
                COALESCE(g.validation_status, 'Enrolled') AS validation_status
            FROM enrollments e
            INNER JOIN academic_terms term ON term.id = e.academic_term_id
            INNER JOIN enrollment_items ei ON ei.enrollment_id = e.id
            INNER JOIN subjects subj ON subj.id = ei.subject_id
            LEFT JOIN grades g ON g.enrollment_item_id = ei.id
            WHERE e.student_id = @sid AND e.status = 'Enrolled'
            ORDER BY term.school_year DESC, FIELD(term.semester, 'Summer', '2nd Semester', '1st Semester'), subj.subject_code;";

        await using (var cmd = new MySqlCommand(gradesSql, conn))
        {
            cmd.Parameters.AddWithValue("@sid", profile.StudentId);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                string sy = reader.GetString("school_year");
                string sem = reader.GetString("semester");
                if (termLookup.TryGetValue(sy + "|" + sem, out var group))
                {
                    group.Subjects.Add(new StudentGradeRecordRow
                    {
                        SchoolYear = sy,
                        Semester = sem,
                        SubjectCode = reader.GetString("subject_code"),
                        SubjectTitle = reader.GetString("subject_title"),
                        Units = reader.GetDecimal("units_snapshot"),
                        FinalGradeCode = reader.GetString("display_grade"),
                        Remarks = reader.GetString("display_remarks"),
                        ValidationStatus = reader.GetString("validation_status")
                    });
                }
            }
        }

        return pageData;
    }

    /// <summary>
    /// Loads the student's assigned curriculum subjects along with passed or currently enrolled status.
    /// </summary>
    public async Task<StudentCurriculumPageData> GetCurriculumChecklistAsync(ulong userId)
    {
        var pageData = new StudentCurriculumPageData();
        await using var conn = await _db.OpenConnectionAsync();
        var profile = await LoadProfileByUserIdAsync(conn, userId);
        pageData.Profile = profile;
        if (profile == null)
        {
            return pageData;
        }

        var prereqs = await LoadCurriculumPrerequisitesAsync(conn, profile.CurriculumId);

        const string sql = @"
            SELECT
                cs.subject_id,
                cs.recommended_year_level,
                cs.recommended_semester,
                cs.is_elective,
                subj.subject_code,
                subj.subject_title,
                subj.lecture_units,
                subj.lab_units,
                subj.total_units,
                MAX(CASE
                    WHEN g.remarks = 'Passed' AND g.validation_status IN ('Validated', 'Locked') THEN 2
                    WHEN stu_enr.enrollment_status = 'Enrolled' AND stu_enr.is_current = 1 THEN 1
                    ELSE 0
                END) AS progress_rank,
                MAX(CASE
                    WHEN g.remarks = 'Passed' AND g.validation_status IN ('Validated', 'Locked') THEN g.final_grade_code
                    ELSE NULL
                END) AS passed_grade
            FROM curriculum_subjects cs
            INNER JOIN subjects subj ON subj.id = cs.subject_id
            LEFT JOIN (
                SELECT ei.id AS enrollment_item_id, ei.subject_id, e.status AS enrollment_status, term.is_current
                FROM enrollments e
                INNER JOIN enrollment_items ei ON ei.enrollment_id = e.id AND ei.item_status = 'Enrolled'
                INNER JOIN academic_terms term ON term.id = e.academic_term_id
                WHERE e.student_id = @studentId
            ) stu_enr ON stu_enr.subject_id = cs.subject_id
            LEFT JOIN grades g ON g.enrollment_item_id = stu_enr.enrollment_item_id
            WHERE cs.curriculum_id = @curriculumId
            GROUP BY
                cs.subject_id, cs.recommended_year_level, cs.recommended_semester, cs.is_elective,
                subj.subject_code, subj.subject_title, subj.lecture_units, subj.lab_units, subj.total_units
            ORDER BY cs.recommended_year_level, FIELD(cs.recommended_semester, '1st Semester', '2nd Semester', 'Summer'), subj.subject_code;";

        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@studentId", profile.StudentId);
        cmd.Parameters.AddWithValue("@curriculumId", profile.CurriculumId);

        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            uint subjectId = reader.GetUInt32("subject_id");
            int rank = Convert.ToInt32(reader["progress_rank"]);
            string statusText = "Not Taken";
            if (rank == 2) statusText = "Passed";
            else if (rank == 1) statusText = "Currently Enrolled";

            string gradeEarned = reader.IsDBNull("passed_grade") ? "-" : reader.GetString("passed_grade");
            string prereqText = "None";
            if (prereqs.TryGetValue(subjectId, out var reqList) && reqList.Count > 0)
            {
                var codes = new List<string>();
                foreach (var req in reqList)
                {
                    codes.Add(req.SubjectCode);
                }
                prereqText = string.Join(", ", codes);
            }

            pageData.Checklist.Add(new CurriculumChecklistRow
            {
                RecommendedYearLevel = reader.GetByte("recommended_year_level"),
                RecommendedSemester = reader.GetString("recommended_semester"),
                SubjectCode = reader.GetString("subject_code"),
                SubjectTitle = reader.GetString("subject_title"),
                LectureUnits = reader.GetDecimal("lecture_units"),
                LabUnits = reader.GetDecimal("lab_units"),
                TotalUnits = reader.GetDecimal("total_units"),
                IsElective = reader.GetBoolean("is_elective"),
                Prerequisites = prereqText,
                CompletionStatus = statusText,
                GradeEarned = gradeEarned
            });
        }

        return pageData;
    }

    private static async Task<StudentPortalProfile?> LoadProfileByUserIdAsync(MySqlConnection conn, ulong userId)
    {
        const string sql = @"
            SELECT
                s.id AS student_id, s.student_number, CONCAT(u.first_name, ' ', u.last_name) AS full_name,
                ap.id AS program_id, ap.program_code, ap.program_name,
                c.id AS curriculum_id, c.curriculum_code,
                s.year_level, s.classification, s.academic_standing
            FROM students s
            INNER JOIN users u ON u.id = s.user_id
            INNER JOIN academic_programs ap ON ap.id = s.academic_program_id
            INNER JOIN curricula c ON c.id = s.curriculum_id
            WHERE s.user_id = @uid
            LIMIT 1;";

        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@uid", userId);
        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        return new StudentPortalProfile
        {
            StudentId = reader.GetUInt64("student_id"),
            StudentNumber = reader.GetString("student_number"),
            FullName = reader.GetString("full_name"),
            ProgramId = reader.GetUInt32("program_id"),
            ProgramCode = reader.GetString("program_code"),
            ProgramName = reader.GetString("program_name"),
            CurriculumId = reader.GetUInt32("curriculum_id"),
            CurriculumCode = reader.GetString("curriculum_code"),
            YearLevel = reader.GetByte("year_level"),
            Classification = reader.GetString("classification"),
            AcademicStanding = reader.GetString("academic_standing")
        };
    }

    private static async Task<StudentEnrollmentSummary?> LoadCurrentTermAsync(MySqlConnection conn)
    {
        const string sql = @"
            SELECT id, school_year, semester, status, default_max_units
            FROM academic_terms
            WHERE is_current = 1
            LIMIT 1;";

        await using var cmd = new MySqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        string status = reader.GetString("status");
        return new StudentEnrollmentSummary
        {
            TermId = reader.GetUInt32("id"),
            SchoolYear = reader.GetString("school_year"),
            Semester = reader.GetString("semester"),
            TermStatus = status,
            IsEnrollmentOpen = status == "Open for Enrollment",
            MaxAllowedUnits = reader.GetDecimal("default_max_units")
        };
    }

    private static async Task<StudentEnrollmentSummary> LoadEnrollmentSummaryAsync(
        MySqlConnection conn,
        ulong studentId,
        StudentEnrollmentSummary summary)
    {
        const string enrSql = @"
            SELECT id, enrollment_reference, status, max_allowed_units, total_enrolled_units, submitted_at
            FROM enrollments
            WHERE student_id = @sid AND academic_term_id = @tid
            LIMIT 1;";

        await using (var cmd = new MySqlCommand(enrSql, conn))
        {
            cmd.Parameters.AddWithValue("@sid", studentId);
            cmd.Parameters.AddWithValue("@tid", summary.TermId);
            await using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                summary.EnrollmentId = reader.GetUInt64("id");
                summary.EnrollmentReference = reader.GetString("enrollment_reference");
                summary.EnrollmentStatus = reader.GetString("status");
                summary.MaxAllowedUnits = reader.GetDecimal("max_allowed_units");
                summary.TotalEnrolledUnits = reader.GetDecimal("total_enrolled_units");
                summary.SubmittedAt = reader.IsDBNull("submitted_at") ? null : reader.GetDateTime("submitted_at");
            }
        }

        if (!summary.EnrollmentId.HasValue)
        {
            return summary;
        }

        const string itemsSql = @"
            SELECT
                ei.id AS item_id,
                ei.subject_offering_id,
                voa.subject_code,
                voa.subject_title,
                voa.section_code,
                COALESCE(voa.instructor_name, 'TBA') AS instructor_name,
                ei.units_snapshot,
                COALESCE(voa.schedule_summary, 'TBA') AS schedule_summary,
                (SELECT COUNT(*) FROM grades g WHERE g.enrollment_item_id = ei.id) AS grade_count
            FROM enrollment_items ei
            INNER JOIN vw_offering_availability voa ON voa.subject_offering_id = ei.subject_offering_id
            WHERE ei.enrollment_id = @eid AND ei.item_status = 'Enrolled'
            ORDER BY voa.subject_code;";

        await using (var cmd = new MySqlCommand(itemsSql, conn))
        {
            cmd.Parameters.AddWithValue("@eid", summary.EnrollmentId.Value);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                bool hasGrade = Convert.ToInt64(reader["grade_count"]) > 0;
                summary.EnrolledSubjects.Add(new EnrolledSubjectRow
                {
                    EnrollmentItemId = reader.GetUInt64("item_id"),
                    SubjectOfferingId = reader.GetUInt64("subject_offering_id"),
                    SubjectCode = reader.GetString("subject_code"),
                    SubjectTitle = reader.GetString("subject_title"),
                    SectionCode = reader.GetString("section_code"),
                    InstructorName = reader.GetString("instructor_name"),
                    Units = reader.GetDecimal("units_snapshot"),
                    Schedule = reader.GetString("schedule_summary"),
                    CanDrop = summary.IsEnrollmentOpen && !hasGrade
                });
            }
        }

        return summary;
    }

    private static async Task<HashSet<uint>> LoadPassedSubjectIdsAsync(MySqlConnection conn, ulong studentId)
    {
        var set = new HashSet<uint>();
        const string sql = @"
            SELECT DISTINCT ei.subject_id
            FROM enrollments e
            INNER JOIN enrollment_items ei ON ei.enrollment_id = e.id
            INNER JOIN grades g ON g.enrollment_item_id = ei.id
            WHERE e.student_id = @sid
              AND g.remarks = 'Passed'
              AND g.validation_status IN ('Validated', 'Locked');";

        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@sid", studentId);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            set.Add(reader.GetUInt32("subject_id"));
        }

        return set;
    }

    private static async Task<HashSet<uint>> LoadCurrentEnrolledSubjectIdsAsync(MySqlConnection conn, ulong? enrollmentId)
    {
        var set = new HashSet<uint>();
        if (!enrollmentId.HasValue)
        {
            return set;
        }

        const string sql = "SELECT subject_id FROM enrollment_items WHERE enrollment_id = @eid AND item_status = 'Enrolled';";
        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@eid", enrollmentId.Value);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            set.Add(reader.GetUInt32("subject_id"));
        }

        return set;
    }

    private static async Task<List<ScheduleSlot>> LoadEnrolledSchedulesAsync(MySqlConnection conn, ulong? enrollmentId)
    {
        var slots = new List<ScheduleSlot>();
        if (!enrollmentId.HasValue)
        {
            return slots;
        }

        const string sql = @"
            SELECT os.subject_offering_id, subj.subject_code, os.day_of_week, os.start_time, os.end_time
            FROM enrollment_items ei
            INNER JOIN offering_schedules os ON os.subject_offering_id = ei.subject_offering_id
            INNER JOIN subjects subj ON subj.id = ei.subject_id
            WHERE ei.enrollment_id = @eid AND ei.item_status = 'Enrolled';";

        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@eid", enrollmentId.Value);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            slots.Add(new ScheduleSlot
            {
                SubjectOfferingId = reader.GetUInt64("subject_offering_id"),
                SubjectCode = reader.GetString("subject_code"),
                DayOfWeek = reader.GetString("day_of_week"),
                StartTime = reader.GetTimeSpan("start_time"),
                EndTime = reader.GetTimeSpan("end_time")
            });
        }

        return slots;
    }

    private static async Task<Dictionary<ulong, List<ScheduleSlot>>> LoadTermOfferingSchedulesAsync(MySqlConnection conn, uint termId)
    {
        var map = new Dictionary<ulong, List<ScheduleSlot>>();
        const string sql = @"
            SELECT os.subject_offering_id, subj.subject_code, os.day_of_week, os.start_time, os.end_time
            FROM offering_schedules os
            INNER JOIN subject_offerings so ON so.id = os.subject_offering_id
            INNER JOIN subjects subj ON subj.id = so.subject_id
            WHERE so.academic_term_id = @tid;";

        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@tid", termId);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            ulong oid = reader.GetUInt64("subject_offering_id");
            if (!map.ContainsKey(oid))
            {
                map[oid] = new List<ScheduleSlot>();
            }

            map[oid].Add(new ScheduleSlot
            {
                SubjectOfferingId = oid,
                SubjectCode = reader.GetString("subject_code"),
                DayOfWeek = reader.GetString("day_of_week"),
                StartTime = reader.GetTimeSpan("start_time"),
                EndTime = reader.GetTimeSpan("end_time")
            });
        }

        return map;
    }

    private static async Task<Dictionary<uint, List<PrerequisiteInfo>>> LoadCurriculumPrerequisitesAsync(MySqlConnection conn, uint curriculumId)
    {
        var map = new Dictionary<uint, List<PrerequisiteInfo>>();
        const string sql = @"
            SELECT sp.subject_id, sp.prerequisite_subject_id, req.subject_code
            FROM subject_prerequisites sp
            INNER JOIN subjects req ON req.id = sp.prerequisite_subject_id
            WHERE sp.curriculum_id = @cid AND sp.requirement_type = 'Prerequisite'
            ORDER BY req.subject_code;";

        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@cid", curriculumId);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            uint sid = reader.GetUInt32("subject_id");
            if (!map.ContainsKey(sid))
            {
                map[sid] = new List<PrerequisiteInfo>();
            }

            map[sid].Add(new PrerequisiteInfo
            {
                SubjectId = reader.GetUInt32("prerequisite_subject_id"),
                SubjectCode = reader.GetString("subject_code")
            });
        }

        return map;
    }

    private static async Task<List<AvailableOfferingRow>> LoadAvailableOfferingsAsync(
        MySqlConnection conn,
        StudentPortalProfile profile,
        StudentEnrollmentSummary enrollment,
        HashSet<uint> passedSubjectIds,
        HashSet<uint> enrolledSubjectIds,
        List<ScheduleSlot> currentSchedules,
        Dictionary<ulong, List<ScheduleSlot>> allTermSchedules,
        Dictionary<uint, List<PrerequisiteInfo>> prereqsBySubject)
    {
        var list = new List<AvailableOfferingRow>();
        const string sql = @"
            SELECT
                so.id AS subject_offering_id,
                so.subject_id,
                subj.subject_code,
                subj.subject_title,
                subj.total_units,
                sec.section_code,
                COALESCE(CONCAT(fu.first_name, ' ', fu.last_name), 'TBA') AS instructor_name,
                so.enrolled_count,
                so.max_capacity,
                (so.max_capacity - so.enrolled_count) AS available_slots,
                so.status,
                COALESCE(voa.schedule_summary, 'TBA') AS schedule_summary,
                cs.recommended_year_level
            FROM subject_offerings so
            INNER JOIN curriculum_subjects cs ON cs.subject_id = so.subject_id AND cs.curriculum_id = @cid
            INNER JOIN subjects subj ON subj.id = so.subject_id
            INNER JOIN sections sec ON sec.id = so.section_id
            LEFT JOIN faculty_profiles fp ON fp.id = so.faculty_id
            LEFT JOIN users fu ON fu.id = fp.user_id
            LEFT JOIN vw_offering_availability voa ON voa.subject_offering_id = so.id
            WHERE so.academic_term_id = @tid
              AND so.status <> 'Cancelled'
            ORDER BY cs.recommended_year_level, subj.subject_code, sec.section_code;";

        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@cid", profile.CurriculumId);
        cmd.Parameters.AddWithValue("@tid", enrollment.TermId);

        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            ulong offeringId = reader.GetUInt64("subject_offering_id");
            uint subjectId = reader.GetUInt32("subject_id");
            decimal units = reader.GetDecimal("total_units");
            int availableSlots = Convert.ToInt32(reader["available_slots"]);
            string status = reader.GetString("status");

            // Compute clear eligibility status for the student
            string note = "Eligible";
            bool eligible = true;

            if (enrolledSubjectIds.Contains(subjectId))
            {
                eligible = false;
                note = "Already enrolled";
            }
            else if (passedSubjectIds.Contains(subjectId))
            {
                eligible = false;
                note = "Already passed";
            }
            else if (!enrollment.IsEnrollmentOpen)
            {
                eligible = false;
                note = "Enrollment closed";
            }
            else if (status != "Open" || availableSlots <= 0)
            {
                eligible = false;
                note = "Section full";
            }
            else if (prereqsBySubject.TryGetValue(subjectId, out var reqs))
            {
                var missing = new List<string>();
                foreach (var req in reqs)
                {
                    if (!passedSubjectIds.Contains(req.SubjectId))
                    {
                        missing.Add(req.SubjectCode);
                    }
                }

                if (missing.Count > 0)
                {
                    eligible = false;
                    note = "Requires " + string.Join(", ", missing);
                }
            }

            if (eligible && enrollment.TotalEnrolledUnits + units > enrollment.MaxAllowedUnits)
            {
                eligible = false;
                note = "Exceeds max units";
            }

            if (eligible && allTermSchedules.TryGetValue(offeringId, out var newSlots))
            {
                foreach (var ns in newSlots)
                {
                    ScheduleSlot? conflict = null;
                    foreach (var os in currentSchedules)
                    {
                        if (os.DayOfWeek == ns.DayOfWeek &&
                            os.StartTime < ns.EndTime &&
                            os.EndTime > ns.StartTime)
                        {
                            conflict = os;
                            break;
                        }
                    }

                    if (conflict != null)
                    {
                        eligible = false;
                        note = $"Conflicts with {conflict.SubjectCode} ({ns.DayOfWeek})";
                        break;
                    }
                }
            }

            list.Add(new AvailableOfferingRow
            {
                SubjectOfferingId = offeringId,
                SubjectId = subjectId,
                SubjectCode = reader.GetString("subject_code"),
                SubjectTitle = reader.GetString("subject_title"),
                Units = units,
                SectionCode = reader.GetString("section_code"),
                InstructorName = reader.GetString("instructor_name"),
                EnrolledCount = reader.GetUInt16("enrolled_count"),
                MaxCapacity = reader.GetUInt16("max_capacity"),
                AvailableSlots = availableSlots,
                Status = status,
                Schedule = reader.GetString("schedule_summary"),
                RecommendedYearLevel = reader.GetByte("recommended_year_level"),
                IsEligible = eligible,
                EligibilityNote = note
            });
        }

        return list;
    }

    private static async Task WriteStudentAuditAsync(
        MySqlConnection conn,
        MySqlTransaction tx,
        ulong userId,
        string action,
        string entity,
        string entityId,
        string details,
        string? ipAddress)
    {
        const string sql = @"
            INSERT INTO audit_logs (user_id, action, entity_name, entity_id, details, ip_address)
            VALUES (@uid, @action, @entity, @eid, @details, @ip);";

        await using var cmd = new MySqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("@uid", userId);
        cmd.Parameters.AddWithValue("@action", action);
        cmd.Parameters.AddWithValue("@entity", entity);
        cmd.Parameters.AddWithValue("@eid", entityId);
        cmd.Parameters.AddWithValue("@details", details);
        cmd.Parameters.AddWithValue("@ip", (object?)ipAddress ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }
}
