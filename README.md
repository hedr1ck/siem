# Student Information and Enrollment Management System (SIEM)

ASP.NET Core Razor Pages (`.NET 10`) web app na naka-connect sa MySQL/MariaDB (`XAMPP`).

---

## 1. Paano Kunin ang Project sa Visual Studio (Unang Gagawin ng Groupmates)

### A. Kunin ang Project (Clone) — Walang Terminal Needed
1. Buksan ang **Visual Studio**.
2. Sa start screen, i-click ang **Clone a repository** *(o sa top menu: **Git → Clone Repository...**)*.
3. Sa **Repository location**, i-paste ito:
   ```text
   https://github.com/hedr1ck/siem.git
   ```
4. I-click ang **Clone** *(automatic nang magbubukas ang solution)*.

### B. Gumawa ng Sariling Branch, Pull, at Push sa Visual Studio
1. Buksan ang **View → Git Changes** (`Ctrl+0, Ctrl+G`).
2. **Gumawa ng branch (once lang):** I-click ang **`main`** dropdown → **New Branch...** → i-type ang role mo (hal. `feature/admission`, `feature/registrar`, `feature/faculty`) → **Create**.
3. **Bago mag-code (kunin ang latest updates):** I-click ang **Pull** (down arrow icon).
4. **Kapag tapos mag-code (i-upload sa GitHub):** Mag-type ng short message → i-click ang **Commit All** → i-click ang **Push** (up arrow icon).

*(Optional kung mas sanay sa Windows PowerShell: `git clone https://github.com/hedr1ck/siem.git`, `cd siem`, `git checkout -b feature/<role>`, tapos `git pull origin main` / `git add .` / `git commit -m "..."` / `git push -u origin HEAD`.)*

---

## 2. Local Setup (XAMPP & Database)

1. Buksan ang **XAMPP Control Panel** at i-start ang **Apache** at **MySQL**.
2. Buksan ang `http://localhost/phpmyadmin` at i-import nang sunod:
   - `database/siem_schema.sql` (gagawa ng `siem_db`, 23 tables, at 3 views)
   - `database/siem_seed.sql` (maglalagay ng roles, Philippine grading policy, sample curricula, offerings, at accounts)
3. Sa **Visual Studio Solution Explorer**, i-right-click ang **`siem`** project → i-click ang **Manage User Secrets**, i-paste ito sa `secrets.json`, at i-save (`Ctrl+S`):
   ```json
   {
     "ConnectionStrings:DefaultConnection": "Server=localhost;Port=3306;Database=siem_db;User ID=root;Password=;SslMode=None;AllowPublicKeyRetrieval=True;",
     "Seed:DefaultPassword": "<your-local-dev-password>"
   }
   ```
4. Pindutin ang **`F5`** sa Visual Studio para i-run ang project.

---

## 3. Mga Seeded Accounts

*(Sa unang start ng app, automatic na iha-hash ang `Seed:DefaultPassword` para sa mga seeded accounts.)*

| Username | Email | Role(s) |
|---|---|---|
| `sysadmin` | `admin@siem.edu.ph` | System Administrator *(Completed)* |
| `chair_ccs` | `chair.ccs@siem.edu.ph` | Department Chairperson *(Completed)* + Faculty |
| `registrar1` | `registrar@siem.edu.ph` | Registrar *(Completed)* |
| `admission1` | `admission@siem.edu.ph` | Admission Officer *(Completed)* |
| `prof_garcia` | `garcia@siem.edu.ph` | Faculty *(Starter Page Ready)* |
| `2025-00001` | `juan.delacruz@siem.edu.ph` | Student — 2nd Yr, `BSIT-2024` *(Completed)* |
| `2026-00001` | `maria.clara@siem.edu.ph` | Student — 1st Yr, `BSIT-2026` *(Completed)* |

---

## 4. Folder Ownership (Para Iwas Merge Conflicts)

- **Shared / Completed Core (Huwag galawin kung hindi napag-usapan)**
  - `siem/Program.cs` — RBAC policies at folder authorization
  - `siem/Data/DatabaseHelper.cs` — MySQL connection helper
  - `siem/Services/AuthService.cs` — Login, hashing, audit log, at student account creation helper
  - `siem/Pages/Shared/_Layout.cshtml` at `siem/wwwroot/css/site.css` — Maroon/White/Yellow shell at sidebar
  - `siem/Pages/Admin/` — System Administrator *(Completed)*
  - `siem/Pages/Chair/` — Department Chairperson *(Completed)*
  - `siem/Pages/Student/` — Student Portal: Enrollment, Grades &amp; Curriculum *(Completed)*
  - `siem/Pages/Registrar/` — Registrar: Programs, Curricula, Offerings &amp; Validation *(Completed, `RegistrarOnly`)*
  - `siem/Pages/Admission/` — Admission Officer: Student Registration, Profiling &amp; Documents *(Completed)*
- **Mga Folder ng Groupmates**
  - `siem/Pages/Faculty/` — `FacultyAccess` policy

---

## 5. Gabay Per Module: Ano ang Gagawin & Anong Database Tables ang Tatawagin

### A. Admission (`siem/Pages/Admission/` — Completed)
- **Built Features:** Student Registration (`YYYY-NNNNN` auto-generated student number + `STUDENT` login account), Profiling &amp; Classification (`Freshman`, `Transferee`, `Continuing`, `Graduating`, `Graduated`), at Secure Document Upload + Verification (`Birth Certificate`, `Valid ID`, `Form 138`, `TOR`, etc.).

### B. Registrar (`siem/Pages/Registrar/` — Completed)
- **Built Features:** Programs, Subjects &amp; Versioned Curricula (`/Registrar/Curricula`), Sections, Rooms, Offerings &amp; Conflict Checking (`/Registrar/Offerings`), at Enrollment &amp; Grade Validation (`/Registrar/Validation`).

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

## 6. Quick C# & UI Snippets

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
