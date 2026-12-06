# Student Information and Enrollment Management System (SIEM)

ASP.NET Core Razor Pages (`.NET 10`) web app na naka-connect sa MySQL/MariaDB (`XAMPP`).

---

## 1. Local Setup (Para sa Groupmates)

1. Buksan ang **XAMPP Control Panel** at i-start ang **Apache** at **MySQL**.
2. Buksan ang `http://localhost/phpmyadmin` at i-import nang sunod:
   - `database/siem_schema.sql` (gagawa ng `siem_db`, 23 tables, at 3 views)
   - `database/siem_seed.sql` (maglalagay ng roles, Philippine grading policy, sample curricula, offerings, at accounts)
3. I-set ang local User Secrets sa terminal (para walang hardcoded password sa `appsettings.json`):
   ```powershell
   dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=localhost;Port=3306;Database=siem_db;User ID=root;Password=;SslMode=None;AllowPublicKeyRetrieval=True;" --project siem/siem.csproj
   dotnet user-secrets set "Seed:DefaultPassword" "<your-local-dev-password>" --project siem/siem.csproj
   ```
4. I-run ang project (`F5` sa Visual Studio o `dotnet run --project siem/siem.csproj --launch-profile http`).

---

## 2. Mga Seeded Accounts

*(Sa unang start ng app, automatic na iha-hash ang `Seed:DefaultPassword` para sa mga seeded accounts.)*

| Username | Email | Role(s) |
|---|---|---|
| `sysadmin` | `admin@siem.edu.ph` | System Administrator *(Completed)* |
| `chair_ccs` | `chair.ccs@siem.edu.ph` | Department Chairperson *(Completed)* + Faculty |
| `registrar1` | `registrar@siem.edu.ph` | Registrar *(Starter Page Ready)* |
| `admission1` | `admission@siem.edu.ph` | Admission Officer *(Starter Page Ready)* |
| `prof_garcia` | `garcia@siem.edu.ph` | Faculty *(Starter Page Ready)* |
| `2025-00001` | `juan.delacruz@siem.edu.ph` | Student — 2nd Yr, `BSIT-2024` *(Completed)* |
| `2026-00001` | `maria.clara@siem.edu.ph` | Student — 1st Yr, `BSIT-2026` *(Completed)* |

---

## 3. Folder Ownership (Para Iwas Merge Conflicts)

- **Shared / Completed Core (Huwag galawin kung hindi napag-usapan)**
  - `siem/Program.cs` — RBAC policies at folder authorization
  - `siem/Data/DatabaseHelper.cs` — MySQL connection helper
  - `siem/Services/AuthService.cs` — Login, hashing, audit log, at student account creation helper
  - `siem/Pages/Shared/_Layout.cshtml` at `siem/wwwroot/css/site.css` — Maroon/White/Yellow shell at sidebar
  - `siem/Pages/Admin/` — System Administrator *(Completed)*
  - `siem/Pages/Chair/` — Department Chairperson *(Completed)*
  - `siem/Pages/Student/` — Student Portal: Enrollment, Grades &amp; Curriculum *(Completed)*
- **Mga Folder ng Groupmates**
  - `siem/Pages/Admission/` — `AdmissionAccess` policy
  - `siem/Pages/Registrar/` — `RegistrarOrAdmin` policy
  - `siem/Pages/Faculty/` — `FacultyAccess` policy

---

## 4. Gabay Per Module: Ano ang Gagawin & Anong Database Tables ang Tatawagin

### A. Admission (`siem/Pages/Admission/`)
- **Mga Dapat Gawin:**
  - Student registration form (personal, contact, guardian, previous school), unique `student_number` generator, at pag-assign ng `academic_program_id` at active `curriculum_id`.
  - Update ng classification (`Freshman`, `Transferee`, `Continuing`, `Graduating`, `Graduated`).
  - Upload at verification (`Pending` / `Verified` / `Rejected`) ng admission files (Birth Cert, ID, Form 138, Good Moral, TOR).
- **Database Tables na Tatawagin:**
  - `users`, `user_roles`, `roles` *(gamitin ang `AuthService.CreateUserAccountInTransactionAsync` para may login agad ang student)*
  - `students`
  - `student_documents`
  - `academic_programs`, `curricula`

### B. Registrar (`siem/Pages/Registrar/`)
- **Mga Dapat Gawin:**
  - Manage `departments`, `academic_programs`, `subjects`, versioned `curricula` (para preserved ang lumang curriculum ng continuing students), at prerequisites.
  - Manage `sections`, `rooms`, `subject_offerings`, at `offering_schedules` (i-check ang room/instructor/section time overlap bago mag-save).
  - I-validate ang student `enrollments` at i-validate/i-lock ang grades na na-submit ng Faculty (`Submitted` -> `Validated` / `Locked`).
- **Database Tables & Views na Tatawagin:**
  - `departments`, `academic_programs`, `curricula`, `subjects`, `curriculum_subjects`, `subject_prerequisites`
  - `academic_terms`, `sections`, `rooms`, `subject_offerings`, `offering_schedules`, `vw_offering_availability`
  - `enrollments`, `enrollment_items`, `grades`, `grade_audit_logs`, `grading_policies`, `vw_student_term_gwa`, `vw_student_cumulative_gwa`

### C. Faculty (`siem/Pages/Faculty/`)
- **Mga Dapat Gawin:**
  - I-display lang ang `subject_offerings` kung saan naka-assign ang logged-in faculty (`faculty_profiles.user_id`).
  - Ipakita ang class roster ng enrolled students (`enrollment_items`).
  - Mag-encode at mag-compute ng grades base sa Philippine grading policy (`1.00–3.00`, `5.00`, `INC`, `DRP`, `W`), save as `Draft` o `Submitted`, at mag-log sa `grade_audit_logs` kapag may binago.
- **Database Tables & Views na Tatawagin:**
  - `faculty_profiles`, `subject_offerings`, `academic_terms`, `subjects`, `sections`, `vw_offering_availability`
  - `enrollments`, `enrollment_items`, `students`, `users`
  - `grading_policies`, `grades`, `grade_audit_logs`

### D. Student (`siem/Pages/Student/` — Completed)
- **Built Features:** Online Enrollment (`FOR UPDATE` seat reservation, prerequisite check, max units check, schedule overlap check, Drop subject), Grades &amp; GWA (`/Student/Grades`), at Curriculum Checklist (`/Student/Curriculum`).
- **Database Tables & Views na Tatawagin:**
  - `students`, `curricula`, `curriculum_subjects`, `subject_prerequisites`
  - `academic_terms`, `subject_offerings`, `offering_schedules`, `vw_offering_availability`
  - `enrollments`, `enrollment_items`
  - `grades`, `vw_student_term_gwa`, `vw_student_cumulative_gwa`

---

## 5. Quick C# & UI Snippets

### Pag-query sa MySQL Gamit ang `DatabaseHelper`
```csharp
await using var conn = await _db.OpenConnectionAsync();
const string sql = "SELECT id, student_number FROM students WHERE user_id = @uid LIMIT 1;";
await using var cmd = new MySqlCommand(sql, conn);
cmd.Parameters.AddWithValue("@uid", currentUserId);
await using var reader = await cmd.ExecuteReaderAsync();
```

### Pagkuha ng Logged-In User ID
```csharp
ulong userId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
```

### Pag-create ng Student Login Account (Admission)
```csharp
await using var conn = await _db.OpenConnectionAsync();
await using var tx = await conn.BeginTransactionAsync();

ulong newUserId = await _authService.CreateUserAccountInTransactionAsync(
    conn, tx,
    username: studentNumber,
    email: input.Email,
    tempPassword: input.TempPassword,
    firstName: input.FirstName,
    middleName: input.MiddleName,
    lastName: input.LastName,
    contactNumber: input.ContactNumber,
    roleCode: RoleCodes.Student,
    createdByUserId: admissionOfficerId);

// Susunod: INSERT INTO students (user_id, student_number, ...) VALUES (@newUserId, ...)
await tx.CommitAsync();
```

### Matching Maroon, White & Yellow CSS Classes
- Header: `<header class="page-head">`, `<h1 class="page-title">`, `<p class="page-subtitle">`
- Cards & Stats: `<section class="surface-card">`, `<section class="stats-grid">` + `<div class="stat-card">`
- Tables: `<table class="table clean-table align-middle mb-0">`
- Buttons: `.btn.btn-yellow` (primary action) at `.btn.btn-outline-maroon` (secondary action)
