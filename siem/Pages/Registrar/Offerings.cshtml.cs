using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MySqlConnector;
using siem.Data;

namespace siem.Pages.Registrar;

[Authorize(Policy = "RegistrarOrAdmin")]
public class OfferingsModel : PageModel
{
    private readonly DatabaseHelper _db;

    public OfferingsModel(DatabaseHelper db)
    {
        _db = db;
    }

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public bool IsError { get; set; }

    public uint? SelectedTermId { get; private set; }
    public TermRow? SelectedTerm { get; private set; }

    public List<TermRow> Terms { get; private set; } = new();
    public List<ProgramOption> Programs { get; private set; } = new();
    public List<SubjectOption> Subjects { get; private set; } = new();
    public List<FacultyOption> Faculties { get; private set; } = new();
    public List<RoomRow> Rooms { get; private set; } = new();
    public List<SectionRow> Sections { get; private set; } = new();
    public List<OfferingRow> Offerings { get; private set; } = new();

    public async Task OnGetAsync(uint? termId)
    {
        await LoadAllAsync(termId);
    }

    public async Task<IActionResult> OnPostAddTermAsync(
        string schoolYear,
        string semester,
        DateTime startDate,
        DateTime endDate,
        DateTime enrollmentStart,
        DateTime enrollmentEnd,
        decimal defaultMaxUnits)
    {
        if (startDate >= endDate)
        {
            SetFlash("Term start date must be earlier than term end date.", true);
            return RedirectToPage();
        }

        if (enrollmentStart >= enrollmentEnd)
        {
            SetFlash("Enrollment start must be earlier than enrollment end.", true);
            return RedirectToPage();
        }

        try
        {
            await using var conn = await _db.OpenConnectionAsync();
            const string sql = @"
                INSERT INTO academic_terms
                    (school_year, semester, start_date, end_date, enrollment_start, enrollment_end, default_max_units, is_current, status)
                VALUES
                    (@sy, @sem, @sDate, @eDate, @enStart, @enEnd, @maxU, 0, 'Upcoming');
                SELECT LAST_INSERT_ID();";
            await using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@sy", schoolYear.Trim());
            cmd.Parameters.AddWithValue("@sem", semester);
            cmd.Parameters.AddWithValue("@sDate", startDate.Date);
            cmd.Parameters.AddWithValue("@eDate", endDate.Date);
            cmd.Parameters.AddWithValue("@enStart", enrollmentStart);
            cmd.Parameters.AddWithValue("@enEnd", enrollmentEnd);
            cmd.Parameters.AddWithValue("@maxU", defaultMaxUnits);

            uint newId = Convert.ToUInt32(await cmd.ExecuteScalarAsync());
            SetFlash($"Academic term '{schoolYear.Trim()} - {semester}' added.");
            return RedirectToPage(new { termId = newId });
        }
        catch (MySqlException ex)
        {
            SetFlash($"Unable to add term: {ex.Message}", true);
            return RedirectToPage();
        }
    }

    public async Task<IActionResult> OnPostSetCurrentTermAsync(uint termId)
    {
        await using var conn = await _db.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();

        await using (var clearCmd = new MySqlCommand("UPDATE academic_terms SET is_current = 0;", conn, tx))
        {
            await clearCmd.ExecuteNonQueryAsync();
        }

        await using (var setCmd = new MySqlCommand("UPDATE academic_terms SET is_current = 1 WHERE id = @id;", conn, tx))
        {
            setCmd.Parameters.AddWithValue("@id", termId);
            await setCmd.ExecuteNonQueryAsync();
        }

        await tx.CommitAsync();
        SetFlash("Active current term updated.");
        return RedirectToPage(new { termId });
    }

    public async Task<IActionResult> OnPostUpdateTermStatusAsync(uint termId, string status)
    {
        string[] allowed = { "Upcoming", "Open for Enrollment", "Ongoing", "Completed", "Closed" };
        if (!allowed.Contains(status))
        {
            SetFlash("Invalid term status.", true);
            return RedirectToPage(new { termId });
        }

        await using var conn = await _db.OpenConnectionAsync();
        const string sql = "UPDATE academic_terms SET status = @status WHERE id = @id;";
        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@status", status);
        cmd.Parameters.AddWithValue("@id", termId);
        await cmd.ExecuteNonQueryAsync();

        SetFlash($"Term status updated to '{status}'.");
        return RedirectToPage(new { termId });
    }

    public async Task<IActionResult> OnPostAddRoomAsync(string roomCode, string building, ushort capacity, string roomType)
    {
        if (string.IsNullOrWhiteSpace(roomCode) || string.IsNullOrWhiteSpace(building) || capacity == 0)
        {
            SetFlash("Room code, building, and positive capacity are required.", true);
            return RedirectToPage();
        }

        try
        {
            await using var conn = await _db.OpenConnectionAsync();
            const string sql = @"
                INSERT INTO rooms (room_code, building, capacity, room_type, is_active)
                VALUES (@code, @bldg, @cap, @type, 1);";
            await using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@code", roomCode.Trim().ToUpperInvariant());
            cmd.Parameters.AddWithValue("@bldg", building.Trim());
            cmd.Parameters.AddWithValue("@cap", capacity);
            cmd.Parameters.AddWithValue("@type", roomType);
            await cmd.ExecuteNonQueryAsync();

            SetFlash($"Room '{roomCode.Trim().ToUpperInvariant()}' added.");
        }
        catch (MySqlException ex)
        {
            SetFlash($"Unable to add room: {ex.Message}", true);
        }

        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostAddSectionAsync(uint termId, uint academicProgramId, byte yearLevel, string sectionCode)
    {
        if (termId == 0 || academicProgramId == 0 || string.IsNullOrWhiteSpace(sectionCode))
        {
            SetFlash("Term, program, and section code are required.", true);
            return RedirectToPage(new { termId });
        }

        try
        {
            await using var conn = await _db.OpenConnectionAsync();
            const string sql = @"
                INSERT INTO sections (section_code, academic_program_id, academic_term_id, year_level, is_active)
                VALUES (@code, @progId, @termId, @yr, 1);";
            await using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@code", sectionCode.Trim().ToUpperInvariant());
            cmd.Parameters.AddWithValue("@progId", academicProgramId);
            cmd.Parameters.AddWithValue("@termId", termId);
            cmd.Parameters.AddWithValue("@yr", yearLevel);
            await cmd.ExecuteNonQueryAsync();

            SetFlash($"Section '{sectionCode.Trim().ToUpperInvariant()}' added.");
        }
        catch (MySqlException ex)
        {
            SetFlash($"Unable to add section: {ex.Message}", true);
        }

        return RedirectToPage(new { termId });
    }

    public async Task<IActionResult> OnPostAddOfferingAsync(
        uint termId,
        uint subjectId,
        ulong sectionId,
        ulong? facultyId,
        ushort maxCapacity)
    {
        if (termId == 0 || subjectId == 0 || sectionId == 0 || maxCapacity == 0)
        {
            SetFlash("Subject, section, and valid max capacity are required.", true);
            return RedirectToPage(new { termId });
        }

        ulong userId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        try
        {
            await using var conn = await _db.OpenConnectionAsync();
            const string sql = @"
                INSERT INTO subject_offerings
                    (academic_term_id, subject_id, section_id, faculty_id, max_capacity, enrolled_count, status, created_by)
                VALUES
                    (@termId, @subjId, @secId, @facId, @cap, 0, 'Open', @uid);";
            await using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@termId", termId);
            cmd.Parameters.AddWithValue("@subjId", subjectId);
            cmd.Parameters.AddWithValue("@secId", sectionId);
            cmd.Parameters.AddWithValue("@facId", facultyId.HasValue && facultyId.Value > 0 ? facultyId.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("@cap", maxCapacity);
            cmd.Parameters.AddWithValue("@uid", userId);
            await cmd.ExecuteNonQueryAsync();

            SetFlash("Subject offering created. You can now assign room and schedule slots.");
        }
        catch (MySqlException ex)
        {
            SetFlash($"Unable to create subject offering: {ex.Message}", true);
        }

        return RedirectToPage(new { termId });
    }

    public async Task<IActionResult> OnPostUpdateOfferingStatusAsync(uint termId, ulong offeringId, string status)
    {
        string[] allowed = { "Open", "Full", "Closed", "Cancelled" };
        if (!allowed.Contains(status))
        {
            SetFlash("Invalid offering status.", true);
            return RedirectToPage(new { termId });
        }

        await using var conn = await _db.OpenConnectionAsync();
        const string sql = "UPDATE subject_offerings SET status = @status WHERE id = @id;";
        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@status", status);
        cmd.Parameters.AddWithValue("@id", offeringId);
        await cmd.ExecuteNonQueryAsync();

        SetFlash($"Offering status updated to '{status}'.");
        return RedirectToPage(new { termId });
    }

    public async Task<IActionResult> OnPostAddScheduleAsync(
        uint termId,
        ulong offeringId,
        uint roomId,
        string dayOfWeek,
        TimeSpan startTime,
        TimeSpan endTime)
    {
        if (offeringId == 0 || roomId == 0)
        {
            SetFlash("Please select both an offering and a room.", true);
            return RedirectToPage(new { termId });
        }

        if (startTime >= endTime)
        {
            SetFlash("Schedule start time must be earlier than end time.", true);
            return RedirectToPage(new { termId });
        }

        string[] validDays = { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };
        if (!validDays.Contains(dayOfWeek))
        {
            SetFlash("Invalid day of week.", true);
            return RedirectToPage(new { termId });
        }

        await using var conn = await _db.OpenConnectionAsync();

        // 1. Load target offering & room capacity
        uint offeringTermId;
        ulong sectionId;
        ulong? facultyId;
        ushort maxCapacity;

        const string offSql = @"
            SELECT academic_term_id, section_id, faculty_id, max_capacity
            FROM subject_offerings
            WHERE id = @id LIMIT 1;";
        await using (var cmd = new MySqlCommand(offSql, conn))
        {
            cmd.Parameters.AddWithValue("@id", offeringId);
            await using var r = await cmd.ExecuteReaderAsync();
            if (!await r.ReadAsync())
            {
                SetFlash("Selected offering was not found.", true);
                return RedirectToPage(new { termId });
            }

            offeringTermId = r.GetUInt32("academic_term_id");
            sectionId = r.GetUInt64("section_id");
            facultyId = r.IsDBNull(r.GetOrdinal("faculty_id")) ? null : r.GetUInt64("faculty_id");
            maxCapacity = r.GetUInt16("max_capacity");
        }

        ushort roomCapacity = 0;
        string roomCode = "";
        await using (var cmd = new MySqlCommand("SELECT room_code, capacity FROM rooms WHERE id = @rid LIMIT 1;", conn))
        {
            cmd.Parameters.AddWithValue("@rid", roomId);
            await using var r = await cmd.ExecuteReaderAsync();
            if (!await r.ReadAsync())
            {
                SetFlash("Selected room was not found.", true);
                return RedirectToPage(new { termId });
            }

            roomCode = r.GetString("room_code");
            roomCapacity = r.GetUInt16("capacity");
        }

        if (maxCapacity > roomCapacity)
        {
            SetFlash($"Capacity conflict: Room {roomCode} only holds {roomCapacity} students, but this offering allows {maxCapacity}.", true);
            return RedirectToPage(new { termId });
        }

        // 2. Room time overlap check
        const string roomConflictSql = @"
            SELECT subj.subject_code, sec.section_code, os.start_time, os.end_time
            FROM offering_schedules os
            INNER JOIN subject_offerings so ON so.id = os.subject_offering_id
            INNER JOIN subjects subj ON subj.id = so.subject_id
            INNER JOIN sections sec ON sec.id = so.section_id
            WHERE so.academic_term_id = @termId
              AND so.status <> 'Cancelled'
              AND os.room_id = @roomId
              AND os.day_of_week = @day
              AND os.start_time < @endTime
              AND os.end_time > @startTime
            LIMIT 1;";
        await using (var cmd = new MySqlCommand(roomConflictSql, conn))
        {
            cmd.Parameters.AddWithValue("@termId", offeringTermId);
            cmd.Parameters.AddWithValue("@roomId", roomId);
            cmd.Parameters.AddWithValue("@day", dayOfWeek);
            cmd.Parameters.AddWithValue("@startTime", startTime);
            cmd.Parameters.AddWithValue("@endTime", endTime);

            await using var r = await cmd.ExecuteReaderAsync();
            if (await r.ReadAsync())
            {
                string conflictSubj = r.GetString("subject_code");
                string conflictSec = r.GetString("section_code");
                TimeSpan cStart = r.GetTimeSpan("start_time");
                TimeSpan cEnd = r.GetTimeSpan("end_time");
                SetFlash($"Room conflict: {roomCode} is already occupied on {dayOfWeek} {cStart:hh\\:mm}-{cEnd:hh\\:mm} by {conflictSubj} ({conflictSec}).", true);
                return RedirectToPage(new { termId });
            }
        }

        // 3. Instructor time overlap check
        if (facultyId.HasValue)
        {
            const string facConflictSql = @"
                SELECT subj.subject_code, sec.section_code, os.start_time, os.end_time
                FROM offering_schedules os
                INNER JOIN subject_offerings so ON so.id = os.subject_offering_id
                INNER JOIN subjects subj ON subj.id = so.subject_id
                INNER JOIN sections sec ON sec.id = so.section_id
                WHERE so.academic_term_id = @termId
                  AND so.status <> 'Cancelled'
                  AND so.faculty_id = @facId
                  AND os.day_of_week = @day
                  AND os.start_time < @endTime
                  AND os.end_time > @startTime
                LIMIT 1;";
            await using var cmd = new MySqlCommand(facConflictSql, conn);
            cmd.Parameters.AddWithValue("@termId", offeringTermId);
            cmd.Parameters.AddWithValue("@facId", facultyId.Value);
            cmd.Parameters.AddWithValue("@day", dayOfWeek);
            cmd.Parameters.AddWithValue("@startTime", startTime);
            cmd.Parameters.AddWithValue("@endTime", endTime);

            await using var r = await cmd.ExecuteReaderAsync();
            if (await r.ReadAsync())
            {
                string conflictSubj = r.GetString("subject_code");
                string conflictSec = r.GetString("section_code");
                TimeSpan cStart = r.GetTimeSpan("start_time");
                TimeSpan cEnd = r.GetTimeSpan("end_time");
                SetFlash($"Instructor conflict: Assigned faculty already teaches {conflictSubj} ({conflictSec}) on {dayOfWeek} {cStart:hh\\:mm}-{cEnd:hh\\:mm}.", true);
                return RedirectToPage(new { termId });
            }
        }

        // 4. Section time overlap check
        const string secConflictSql = @"
            SELECT subj.subject_code, os.start_time, os.end_time
            FROM offering_schedules os
            INNER JOIN subject_offerings so ON so.id = os.subject_offering_id
            INNER JOIN subjects subj ON subj.id = so.subject_id
            WHERE so.academic_term_id = @termId
              AND so.status <> 'Cancelled'
              AND so.section_id = @secId
              AND os.day_of_week = @day
              AND os.start_time < @endTime
              AND os.end_time > @startTime
            LIMIT 1;";
        await using (var cmd = new MySqlCommand(secConflictSql, conn))
        {
            cmd.Parameters.AddWithValue("@termId", offeringTermId);
            cmd.Parameters.AddWithValue("@secId", sectionId);
            cmd.Parameters.AddWithValue("@day", dayOfWeek);
            cmd.Parameters.AddWithValue("@startTime", startTime);
            cmd.Parameters.AddWithValue("@endTime", endTime);

            await using var r = await cmd.ExecuteReaderAsync();
            if (await r.ReadAsync())
            {
                string conflictSubj = r.GetString("subject_code");
                TimeSpan cStart = r.GetTimeSpan("start_time");
                TimeSpan cEnd = r.GetTimeSpan("end_time");
                SetFlash($"Section conflict: This section already has {conflictSubj} on {dayOfWeek} {cStart:hh\\:mm}-{cEnd:hh\\:mm}.", true);
                return RedirectToPage(new { termId });
            }
        }

        // 5. Save schedule slot
        try
        {
            const string insertSql = @"
                INSERT INTO offering_schedules (subject_offering_id, room_id, day_of_week, start_time, end_time)
                VALUES (@offId, @roomId, @day, @startTime, @endTime);";
            await using var cmd = new MySqlCommand(insertSql, conn);
            cmd.Parameters.AddWithValue("@offId", offeringId);
            cmd.Parameters.AddWithValue("@roomId", roomId);
            cmd.Parameters.AddWithValue("@day", dayOfWeek);
            cmd.Parameters.AddWithValue("@startTime", startTime);
            cmd.Parameters.AddWithValue("@endTime", endTime);
            await cmd.ExecuteNonQueryAsync();

            SetFlash($"Schedule ({dayOfWeek} {startTime:hh\\:mm}-{endTime:hh\\:mm} in {roomCode}) added with no conflicts.");
        }
        catch (MySqlException ex)
        {
            SetFlash($"Unable to save schedule: {ex.Message}", true);
        }

        return RedirectToPage(new { termId });
    }

    public async Task<IActionResult> OnPostRemoveScheduleAsync(uint termId, ulong scheduleId)
    {
        await using var conn = await _db.OpenConnectionAsync();
        await using var cmd = new MySqlCommand("DELETE FROM offering_schedules WHERE id = @id;", conn);
        cmd.Parameters.AddWithValue("@id", scheduleId);
        await cmd.ExecuteNonQueryAsync();

        SetFlash("Schedule slot removed.");
        return RedirectToPage(new { termId });
    }

    private async Task LoadAllAsync(uint? requestedTermId)
    {
        await using var conn = await _db.OpenConnectionAsync();

        // Academic Terms
        await using (var cmd = new MySqlCommand(@"
            SELECT id, school_year, semester, start_date, end_date, enrollment_start, enrollment_end,
                   default_max_units, is_current, status
            FROM academic_terms
            ORDER BY is_current DESC, id DESC;", conn))
        await using (var r = await cmd.ExecuteReaderAsync())
        {
            while (await r.ReadAsync())
            {
                Terms.Add(new TermRow
                {
                    Id = r.GetUInt32("id"),
                    SchoolYear = r.GetString("school_year"),
                    Semester = r.GetString("semester"),
                    StartDate = r.GetDateTime("start_date"),
                    EndDate = r.GetDateTime("end_date"),
                    EnrollmentStart = r.GetDateTime("enrollment_start"),
                    EnrollmentEnd = r.GetDateTime("enrollment_end"),
                    DefaultMaxUnits = r.GetDecimal("default_max_units"),
                    IsCurrent = r.GetBoolean("is_current"),
                    Status = r.GetString("status")
                });
            }
        }

        if (Terms.Count > 0)
        {
            SelectedTerm = requestedTermId.HasValue
                ? Terms.FirstOrDefault(t => t.Id == requestedTermId.Value)
                : Terms.FirstOrDefault(t => t.IsCurrent);
            SelectedTerm ??= Terms[0];
            SelectedTermId = SelectedTerm.Id;
        }

        // Programs
        await using (var cmd = new MySqlCommand(
            "SELECT id, program_code FROM academic_programs WHERE is_active = 1 ORDER BY program_code;", conn))
        await using (var r = await cmd.ExecuteReaderAsync())
        {
            while (await r.ReadAsync())
            {
                Programs.Add(new ProgramOption
                {
                    Id = r.GetUInt32("id"),
                    ProgramCode = r.GetString("program_code")
                });
            }
        }

        // Subjects
        await using (var cmd = new MySqlCommand(
            "SELECT id, subject_code, subject_title, total_units FROM subjects WHERE is_active = 1 ORDER BY subject_code;", conn))
        await using (var r = await cmd.ExecuteReaderAsync())
        {
            while (await r.ReadAsync())
            {
                Subjects.Add(new SubjectOption
                {
                    Id = r.GetUInt32("id"),
                    SubjectCode = r.GetString("subject_code"),
                    SubjectTitle = r.GetString("subject_title"),
                    TotalUnits = r.GetDecimal("total_units")
                });
            }
        }

        // Faculty
        await using (var cmd = new MySqlCommand(@"
            SELECT fp.id, fp.employee_number, CONCAT(u.last_name, ', ', u.first_name) AS full_name
            FROM faculty_profiles fp
            INNER JOIN users u ON u.id = fp.user_id
            WHERE fp.employment_status <> 'Inactive' AND u.is_active = 1
            ORDER BY u.last_name, u.first_name;", conn))
        await using (var r = await cmd.ExecuteReaderAsync())
        {
            while (await r.ReadAsync())
            {
                Faculties.Add(new FacultyOption
                {
                    FacultyId = r.GetUInt64("id"),
                    EmployeeNumber = r.GetString("employee_number"),
                    FullName = r.GetString("full_name")
                });
            }
        }

        // Rooms
        await using (var cmd = new MySqlCommand(
            "SELECT id, room_code, building, capacity, room_type FROM rooms WHERE is_active = 1 ORDER BY room_code;", conn))
        await using (var r = await cmd.ExecuteReaderAsync())
        {
            while (await r.ReadAsync())
            {
                Rooms.Add(new RoomRow
                {
                    Id = r.GetUInt32("id"),
                    RoomCode = r.GetString("room_code"),
                    Building = r.GetString("building"),
                    Capacity = r.GetUInt16("capacity"),
                    RoomType = r.GetString("room_type")
                });
            }
        }

        if (SelectedTermId.HasValue)
        {
            // Sections for selected term
            await using (var cmd = new MySqlCommand(@"
                SELECT sec.id, sec.section_code, sec.year_level, ap.program_code
                FROM sections sec
                INNER JOIN academic_programs ap ON ap.id = sec.academic_program_id
                WHERE sec.academic_term_id = @termId AND sec.is_active = 1
                ORDER BY ap.program_code, sec.year_level, sec.section_code;", conn))
            {
                cmd.Parameters.AddWithValue("@termId", SelectedTermId.Value);
                await using var r = await cmd.ExecuteReaderAsync();
                while (await r.ReadAsync())
                {
                    Sections.Add(new SectionRow
                    {
                        Id = r.GetUInt64("id"),
                        SectionCode = r.GetString("section_code"),
                        YearLevel = r.GetByte("year_level"),
                        ProgramCode = r.GetString("program_code")
                    });
                }
            }

            // Offerings for selected term
            var offeringMap = new Dictionary<ulong, OfferingRow>();
            await using (var cmd = new MySqlCommand(@"
                SELECT so.id, subj.subject_code, subj.subject_title, subj.total_units,
                       sec.section_code,
                       COALESCE(CONCAT(fu.last_name, ', ', fu.first_name), 'TBA') AS instructor_name,
                       so.max_capacity, so.enrolled_count, so.status
                FROM subject_offerings so
                INNER JOIN subjects subj ON subj.id = so.subject_id
                INNER JOIN sections sec ON sec.id = so.section_id
                LEFT JOIN faculty_profiles fp ON fp.id = so.faculty_id
                LEFT JOIN users fu ON fu.id = fp.user_id
                WHERE so.academic_term_id = @termId
                ORDER BY subj.subject_code, sec.section_code;", conn))
            {
                cmd.Parameters.AddWithValue("@termId", SelectedTermId.Value);
                await using var r = await cmd.ExecuteReaderAsync();
                while (await r.ReadAsync())
                {
                    var row = new OfferingRow
                    {
                        Id = r.GetUInt64("id"),
                        SubjectCode = r.GetString("subject_code"),
                        SubjectTitle = r.GetString("subject_title"),
                        TotalUnits = r.GetDecimal("total_units"),
                        SectionCode = r.GetString("section_code"),
                        InstructorName = r.GetString("instructor_name"),
                        MaxCapacity = r.GetUInt16("max_capacity"),
                        EnrolledCount = r.GetUInt16("enrolled_count"),
                        Status = r.GetString("status")
                    };
                    Offerings.Add(row);
                    offeringMap[row.Id] = row;
                }
            }

            if (offeringMap.Count > 0)
            {
                await using var schCmd = new MySqlCommand(@"
                    SELECT os.id, os.subject_offering_id, os.day_of_week, os.start_time, os.end_time, r.room_code
                    FROM offering_schedules os
                    INNER JOIN subject_offerings so ON so.id = os.subject_offering_id
                    INNER JOIN rooms r ON r.id = os.room_id
                    WHERE so.academic_term_id = @termId
                    ORDER BY FIELD(os.day_of_week, 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'), os.start_time;", conn);
                schCmd.Parameters.AddWithValue("@termId", SelectedTermId.Value);
                await using var r = await schCmd.ExecuteReaderAsync();
                while (await r.ReadAsync())
                {
                    ulong offId = r.GetUInt64("subject_offering_id");
                    if (offeringMap.TryGetValue(offId, out var offering))
                    {
                        offering.Schedules.Add(new ScheduleSlotRow
                        {
                            Id = r.GetUInt64("id"),
                            DayOfWeek = r.GetString("day_of_week"),
                            StartTime = r.GetTimeSpan("start_time"),
                            EndTime = r.GetTimeSpan("end_time"),
                            RoomCode = r.GetString("room_code")
                        });
                    }
                }
            }
        }
    }

    private void SetFlash(string message, bool isError = false)
    {
        StatusMessage = message;
        IsError = isError;
    }

    public sealed class TermRow
    {
        public uint Id { get; set; }
        public string SchoolYear { get; set; } = "";
        public string Semester { get; set; } = "";
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public DateTime EnrollmentStart { get; set; }
        public DateTime EnrollmentEnd { get; set; }
        public decimal DefaultMaxUnits { get; set; }
        public bool IsCurrent { get; set; }
        public string Status { get; set; } = "";
    }

    public sealed class ProgramOption
    {
        public uint Id { get; set; }
        public string ProgramCode { get; set; } = "";
    }

    public sealed class SubjectOption
    {
        public uint Id { get; set; }
        public string SubjectCode { get; set; } = "";
        public string SubjectTitle { get; set; } = "";
        public decimal TotalUnits { get; set; }
    }

    public sealed class FacultyOption
    {
        public ulong FacultyId { get; set; }
        public string EmployeeNumber { get; set; } = "";
        public string FullName { get; set; } = "";
    }

    public sealed class RoomRow
    {
        public uint Id { get; set; }
        public string RoomCode { get; set; } = "";
        public string Building { get; set; } = "";
        public ushort Capacity { get; set; }
        public string RoomType { get; set; } = "";
    }

    public sealed class SectionRow
    {
        public ulong Id { get; set; }
        public string SectionCode { get; set; } = "";
        public byte YearLevel { get; set; }
        public string ProgramCode { get; set; } = "";
    }

    public sealed class OfferingRow
    {
        public ulong Id { get; set; }
        public string SubjectCode { get; set; } = "";
        public string SubjectTitle { get; set; } = "";
        public decimal TotalUnits { get; set; }
        public string SectionCode { get; set; } = "";
        public string InstructorName { get; set; } = "";
        public ushort MaxCapacity { get; set; }
        public ushort EnrolledCount { get; set; }
        public string Status { get; set; } = "";
        public List<ScheduleSlotRow> Schedules { get; set; } = new();
    }

    public sealed class ScheduleSlotRow
    {
        public ulong Id { get; set; }
        public string DayOfWeek { get; set; } = "";
        public TimeSpan StartTime { get; set; }
        public TimeSpan EndTime { get; set; }
        public string RoomCode { get; set; } = "";
    }
}
