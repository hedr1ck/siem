-- ============================================================================
-- Student Information and Enrollment Management System (SIEM)
-- Sample Seed Data & Verification Queries (Philippine College Context)
-- Run AFTER siem_schema.sql in XAMPP phpMyAdmin or MySQL CLI.
--
-- SECURITY NOTE:
--   `password_hash` values below are non-usable placeholders.
--   Replace them via the ASP.NET Core password hasher during app startup seeding.
-- ============================================================================

USE `siem_db`;

-- ----------------------------------------------------------------------------
-- 1. Roles (All 6 Intended Users from System Specification)
-- ----------------------------------------------------------------------------
INSERT INTO `roles` (`id`, `code`, `name`, `description`) VALUES
  (1, 'SYS_ADMIN',   'System Administrator',   'Manages system configuration, roles, and user accounts'),
  (2, 'REGISTRAR',   'Registrar',              'Manages curricula, student records, enrollment, and grade validation'),
  (3, 'ADMISSION',   'Admission Officer',      'Processes new student applications, profiling, and admission documents'),
  (4, 'FACULTY',     'Faculty',                'Encodes and manages student grades for assigned subject offerings'),
  (5, 'STUDENT',     'Student',                'Views academic records, curriculum checklist, and processes online enrollment'),
  (6, 'DEPT_CHAIR',  'Department Chairperson', 'Monitors student academic performance and department offerings')
ON DUPLICATE KEY UPDATE `name` = VALUES(`name`);

-- ----------------------------------------------------------------------------
-- 2. Philippine College Grading Policy (1.00 - 3.00 Passing, 5.00 Failed, INC/DRP/W)
-- ----------------------------------------------------------------------------
INSERT INTO `grading_policies`
  (`policy_code`, `grade_code`, `grade_point`, `min_percentage`, `max_percentage`, `description`, `is_passing`, `counts_in_gwa`, `is_active`)
VALUES
  ('PH-COLLEGE-2026', '1.00', 1.00, 97.00, 100.00, 'Excellent',          1, 1, 1),
  ('PH-COLLEGE-2026', '1.25', 1.25, 94.00,  96.99, 'Superior',           1, 1, 1),
  ('PH-COLLEGE-2026', '1.50', 1.50, 91.00,  93.99, 'Very Good',          1, 1, 1),
  ('PH-COLLEGE-2026', '1.75', 1.75, 88.00,  90.99, 'Good',               1, 1, 1),
  ('PH-COLLEGE-2026', '2.00', 2.00, 85.00,  87.99, 'Very Satisfactory',  1, 1, 1),
  ('PH-COLLEGE-2026', '2.25', 2.25, 82.00,  84.99, 'Satisfactory',       1, 1, 1),
  ('PH-COLLEGE-2026', '2.50', 2.50, 79.00,  81.99, 'Fairly Satisfactory',1, 1, 1),
  ('PH-COLLEGE-2026', '2.75', 2.75, 76.00,  78.99, 'Fair',               1, 1, 1),
  ('PH-COLLEGE-2026', '3.00', 3.00, 75.00,  75.99, 'Passed',             1, 1, 1),
  ('PH-COLLEGE-2026', '5.00', 5.00,  0.00,  74.99, 'Failed',             0, 1, 1),
  ('PH-COLLEGE-2026', 'INC',  NULL,  NULL,   NULL, 'Incomplete',         0, 0, 1),
  ('PH-COLLEGE-2026', 'DRP',  NULL,  NULL,   NULL, 'Dropped',            0, 0, 1),
  ('PH-COLLEGE-2026', 'W',    NULL,  NULL,   NULL, 'Withdrawn',          0, 0, 1)
ON DUPLICATE KEY UPDATE `description` = VALUES(`description`);

-- ----------------------------------------------------------------------------
-- 3. Default System Settings
-- ----------------------------------------------------------------------------
INSERT INTO `system_settings` (`setting_key`, `setting_value`, `description`) VALUES
  ('institution_name',       'SIEM College of Computing & Sciences', 'Official institution name shown on reports and COR'),
  ('active_grading_policy',  'PH-COLLEGE-2026',                      'Active grading policy code'),
  ('default_max_units',      '24.0',                                 'Default maximum allowed units per regular semester'),
  ('max_upload_size_mb',     '5',                                    'Maximum file upload size for student admission documents'),
  ('inc_completion_months',  '12',                                   'Allowed months to complete an INC grade before lapsing')
ON DUPLICATE KEY UPDATE `setting_value` = VALUES(`setting_value`);

-- ----------------------------------------------------------------------------
-- 4. Sample Users & Role Assignments (One per Role + Dual-Role Chairperson/Faculty)
-- ----------------------------------------------------------------------------
INSERT INTO `users` (`id`, `username`, `email`, `password_hash`, `first_name`, `middle_name`, `last_name`, `contact_number`, `must_change_password`) VALUES
  (1, 'sysadmin',    'admin@siem.edu.ph',       '__REPLACE_WITH_HASH_ON_APP_SEED__', 'Elena',   'Reyes',  'Santos',    '09171000001', 1),
  (2, 'registrar1',  'registrar@siem.edu.ph',   '__REPLACE_WITH_HASH_ON_APP_SEED__', 'Marco',   'Cruz',   'Villanueva','09171000002', 1),
  (3, 'admission1',  'admission@siem.edu.ph',   '__REPLACE_WITH_HASH_ON_APP_SEED__', 'Clarissa','Diaz',   'Mendoza',   '09171000003', 1),
  (4, 'chair_ccs',   'chair.ccs@siem.edu.ph',   '__REPLACE_WITH_HASH_ON_APP_SEED__', 'Roberto', 'Lim',    'Aquino',    '09171000004', 1),
  (5, 'prof_garcia', 'garcia@siem.edu.ph',      '__REPLACE_WITH_HASH_ON_APP_SEED__', 'Liza',    'Bautista','Garcia',   '09171000005', 1),
  (6, '2025-00001',  'juan.delacruz@siem.edu.ph','__REPLACE_WITH_HASH_ON_APP_SEED__','Juan',    'Pablo',  'Dela Cruz', '09171000006', 1),
  (7, '2026-00001',  'maria.clara@siem.edu.ph', '__REPLACE_WITH_HASH_ON_APP_SEED__', 'Maria',   'Teresa', 'Ramos',     '09171000007', 1)
ON DUPLICATE KEY UPDATE `email` = VALUES(`email`);

INSERT INTO `user_roles` (`user_id`, `role_id`, `assigned_by`) VALUES
  (1, 1, 1), -- sysadmin -> System Administrator
  (2, 2, 1), -- registrar1 -> Registrar
  (3, 3, 1), -- admission1 -> Admission Officer
  (4, 6, 1), -- chair_ccs -> Department Chairperson
  (4, 4, 1), -- chair_ccs -> also Faculty (can teach & encode grades)
  (5, 4, 1), -- prof_garcia -> Faculty
  (6, 5, 3), -- Juan -> Student
  (7, 5, 3)  -- Maria -> Student
ON DUPLICATE KEY UPDATE `assigned_by` = VALUES(`assigned_by`);

-- ----------------------------------------------------------------------------
-- 5. Departments, Faculty, Academic Programs & Versioned Curricula
-- ----------------------------------------------------------------------------
INSERT INTO `departments` (`id`, `department_code`, `department_name`, `chairperson_user_id`) VALUES
  (1, 'CCS', 'College of Computer Studies', 4),
  (2, 'CBA', 'College of Business Administration', NULL)
ON DUPLICATE KEY UPDATE `department_name` = VALUES(`department_name`);

INSERT INTO `faculty_profiles` (`id`, `user_id`, `employee_number`, `department_id`, `academic_rank`, `employment_status`) VALUES
  (1, 4, 'EMP-2020-010', 1, 'Associate Professor', 'Full-Time'),
  (2, 5, 'EMP-2022-045', 1, 'Assistant Professor', 'Full-Time')
ON DUPLICATE KEY UPDATE `academic_rank` = VALUES(`academic_rank`);

INSERT INTO `academic_programs` (`id`, `department_id`, `program_code`, `program_name`, `degree_level`, `duration_years`) VALUES
  (1, 1, 'BSIT', 'Bachelor of Science in Information Technology', 'Bachelor', 4),
  (2, 1, 'BSCS', 'Bachelor of Science in Computer Science',       'Bachelor', 4)
ON DUPLICATE KEY UPDATE `program_name` = VALUES(`program_name`);

-- Two versions of BSIT curriculum to demonstrate historical preservation
INSERT INTO `curricula` (`id`, `academic_program_id`, `curriculum_code`, `effective_academic_year`, `version_number`, `description`, `total_required_units`, `is_active`, `created_by`) VALUES
  (1, 1, 'BSIT-2024', '2024-2025', 1, 'BSIT Curriculum 2024 Edition (Legacy for continuing students)', 156.0, 0, 2),
  (2, 1, 'BSIT-2026', '2026-2027', 2, 'BSIT Curriculum 2026 Edition (Updated CHED-aligned)',           160.0, 1, 2)
ON DUPLICATE KEY UPDATE `description` = VALUES(`description`);

-- ----------------------------------------------------------------------------
-- 6. Subjects, Curriculum Subjects & Prerequisites
-- ----------------------------------------------------------------------------
INSERT INTO `subjects` (`id`, `subject_code`, `subject_title`, `description`, `lecture_units`, `lab_units`, `total_units`) VALUES
  (1, 'IT101', 'Introduction to Computing',        'Foundations of computing systems and IT careers',         2.0, 1.0, 3.0),
  (2, 'IT102', 'Computer Programming 1',           'Structured programming concepts and problem solving',     2.0, 1.0, 3.0),
  (3, 'IT103', 'Computer Programming 2',           'Object-oriented programming and intermediate algorithms', 2.0, 1.0, 3.0),
  (4, 'IT201', 'Data Structures and Algorithms',   'Linear and non-linear data structures and complexity',    2.0, 1.0, 3.0),
  (5, 'IT202', 'Information Management (DBMS)',    'Relational database design, SQL, and normalization',      2.0, 1.0, 3.0),
  (6, 'GE101', 'Understanding the Self',           'General Education core course',                           3.0, 0.0, 3.0)
ON DUPLICATE KEY UPDATE `subject_title` = VALUES(`subject_title`);

-- Assign subjects to BSIT-2024 (Curriculum 1) and BSIT-2026 (Curriculum 2)
INSERT INTO `curriculum_subjects` (`curriculum_id`, `subject_id`, `recommended_year_level`, `recommended_semester`, `is_elective`) VALUES
  (1, 1, 1, '1st Semester', 0),
  (1, 2, 1, '1st Semester', 0),
  (1, 6, 1, '1st Semester', 0),
  (1, 3, 1, '2nd Semester', 0),
  (1, 4, 2, '1st Semester', 0),
  (1, 5, 2, '1st Semester', 0),
  (2, 1, 1, '1st Semester', 0),
  (2, 2, 1, '1st Semester', 0),
  (2, 6, 1, '1st Semester', 0),
  (2, 3, 1, '2nd Semester', 0),
  (2, 4, 2, '1st Semester', 0),
  (2, 5, 2, '1st Semester', 0)
ON DUPLICATE KEY UPDATE `recommended_year_level` = VALUES(`recommended_year_level`);

-- Prerequisites: IT103 requires IT102; IT201 requires IT103; IT202 requires IT102
INSERT INTO `subject_prerequisites` (`curriculum_id`, `subject_id`, `prerequisite_subject_id`, `requirement_type`, `min_passing_grade`) VALUES
  (1, 3, 2, 'Prerequisite', 3.00),
  (1, 4, 3, 'Prerequisite', 3.00),
  (1, 5, 2, 'Prerequisite', 3.00),
  (2, 3, 2, 'Prerequisite', 3.00),
  (2, 4, 3, 'Prerequisite', 3.00),
  (2, 5, 2, 'Prerequisite', 3.00)
ON DUPLICATE KEY UPDATE `min_passing_grade` = VALUES(`min_passing_grade`);

-- ----------------------------------------------------------------------------
-- 7. Students & Admission Documents
-- ----------------------------------------------------------------------------
INSERT INTO `students`
  (`id`, `user_id`, `student_number`, `academic_program_id`, `curriculum_id`, `year_level`, `classification`, `academic_standing`,
   `date_of_birth`, `sex`, `civil_status`, `home_address`, `guardian_name`, `guardian_contact`, `previous_school`, `admission_date`, `registered_by_user_id`)
VALUES
  -- Juan is Continuing under legacy BSIT-2024 curriculum (v1)
  (1, 6, '2025-00001', 1, 1, 2, 'Continuing', 'Regular', '2006-05-14', 'Male',   'Single', 'Quezon City, Metro Manila', 'Pedro Dela Cruz', '09181112222', 'Quezon City Science High School', '2025-08-01', 3),
  -- Maria is Freshman under new BSIT-2026 curriculum (v2)
  (2, 7, '2026-00001', 1, 2, 1, 'Freshman',   'Regular', '2007-11-22', 'Female', 'Single', 'Pasig City, Metro Manila',  'Elena Ramos',     '09183334444', 'Pasig National High School',      '2026-07-15', 3)
ON DUPLICATE KEY UPDATE `classification` = VALUES(`classification`);

INSERT INTO `student_documents`
  (`student_id`, `document_type`, `original_file_name`, `stored_file_path`, `mime_type`, `file_size_bytes`, `verification_status`, `verified_by_user_id`, `verified_at`)
VALUES
  (2, 'Birth Certificate',       'psa_birth_cert_maria.pdf', 'uploads/students/2026-00001/psa_birth_cert.pdf', 'application/pdf', 428120, 'Verified', 3, '2026-07-16 10:15:00'),
  (2, 'Form 138 / Report Card',  'form138_maria.pdf',        'uploads/students/2026-00001/form138.pdf',        'application/pdf', 315400, 'Verified', 3, '2026-07-16 10:16:00'),
  (2, 'Valid ID',                'school_id_maria.jpg',      'uploads/students/2026-00001/valid_id.jpg',       'image/jpeg',      194200, 'Pending',  NULL, NULL);

-- ----------------------------------------------------------------------------
-- 8. Academic Terms, Rooms, Sections, Offerings & Schedules
-- ----------------------------------------------------------------------------
INSERT INTO `academic_terms` (`id`, `school_year`, `semester`, `start_date`, `end_date`, `enrollment_start`, `enrollment_end`, `default_max_units`, `is_current`, `status`) VALUES
  (1, '2025-2026', '1st Semester', '2025-08-18', '2025-12-19', '2025-08-01 08:00:00', '2025-08-15 17:00:00', 24.0, 0, 'Completed'),
  (2, '2025-2026', '2nd Semester', '2026-01-12', '2026-05-22', '2026-01-02 08:00:00', '2026-01-10 17:00:00', 24.0, 0, 'Completed'),
  (3, '2026-2027', '1st Semester', '2026-08-17', '2026-12-18', '2026-08-01 08:00:00', '2026-08-21 17:00:00', 24.0, 1, 'Open for Enrollment')
ON DUPLICATE KEY UPDATE `status` = VALUES(`status`);

INSERT INTO `rooms` (`id`, `room_code`, `building`, `floor`, `capacity`, `room_type`) VALUES
  (1, 'CCS-201',  'CCS Building', '2nd Floor', 40, 'Lecture'),
  (2, 'COMLAB-1', 'CCS Building', '3rd Floor', 35, 'Computer Lab'),
  (3, 'MAIN-105', 'Main Building','1st Floor', 45, 'Lecture')
ON DUPLICATE KEY UPDATE `capacity` = VALUES(`capacity`);

INSERT INTO `sections` (`id`, `section_code`, `academic_program_id`, `academic_term_id`, `year_level`, `adviser_faculty_id`) VALUES
  (1, 'BSIT-1A', 1, 1, 1, 2),
  (2, 'BSIT-1A', 1, 2, 1, 2),
  (3, 'BSIT-1A', 1, 3, 1, 2),
  (4, 'BSIT-2A', 1, 3, 2, 1)
ON DUPLICATE KEY UPDATE `adviser_faculty_id` = VALUES(`adviser_faculty_id`);

INSERT INTO `subject_offerings` (`id`, `academic_term_id`, `subject_id`, `section_id`, `faculty_id`, `max_capacity`, `enrolled_count`, `status`, `created_by`) VALUES
  -- Historical terms (Juan's completed subjects)
  (1, 1, 1, 1, 2, 40, 1, 'Closed', 2), -- IT101 (2025-2026 1st)
  (2, 1, 2, 1, 2, 40, 1, 'Closed', 2), -- IT102 (2025-2026 1st)
  (3, 2, 3, 2, 1, 40, 1, 'Closed', 2), -- IT103 (2025-2026 2nd)
  -- Current term 2026-2027 1st Sem offerings
  (4, 3, 1, 3, 2, 35, 1, 'Open',   2), -- IT101 BSIT-1A
  (5, 3, 2, 3, 2, 35, 1, 'Open',   2), -- IT102 BSIT-1A
  (6, 3, 6, 3, 1, 40, 1, 'Open',   2), -- GE101 BSIT-1A
  (7, 3, 4, 4, 1, 35, 1, 'Open',   2), -- IT201 BSIT-2A (prereq: IT103)
  (8, 3, 5, 4, 2, 35, 1, 'Open',   2)  -- IT202 BSIT-2A (prereq: IT102)
ON DUPLICATE KEY UPDATE `enrolled_count` = VALUES(`enrolled_count`);

INSERT INTO `offering_schedules` (`subject_offering_id`, `room_id`, `day_of_week`, `start_time`, `end_time`) VALUES
  -- BSIT-1A (2026-2027 1st Sem)
  (4, 1, 'Mon', '08:00:00', '09:30:00'),
  (4, 2, 'Wed', '08:00:00', '09:30:00'),
  (5, 1, 'Tue', '08:00:00', '09:30:00'),
  (5, 2, 'Thu', '08:00:00', '09:30:00'),
  (6, 3, 'Fri', '09:00:00', '12:00:00'),
  -- BSIT-2A (2026-2027 1st Sem)
  (7, 1, 'Mon', '10:00:00', '11:30:00'),
  (7, 2, 'Wed', '10:00:00', '11:30:00'),
  (8, 1, 'Tue', '10:00:00', '11:30:00'),
  (8, 2, 'Thu', '10:00:00', '11:30:00');

-- ----------------------------------------------------------------------------
-- 9. Sample Enrollments, Enrollment Items & Validated Grades
-- ----------------------------------------------------------------------------
INSERT INTO `enrollments`
  (`id`, `enrollment_reference`, `student_id`, `academic_term_id`, `curriculum_id`, `year_level_snapshot`, `max_allowed_units`, `total_enrolled_units`, `status`, `submitted_at`, `validated_by_user_id`, `validated_at`)
VALUES
  (1, 'ENR-2025-1-00001', 1, 1, 1, 1, 24.0, 6.0, 'Enrolled', '2025-08-05 09:00:00', 2, '2025-08-05 10:00:00'),
  (2, 'ENR-2025-2-00001', 1, 2, 1, 1, 24.0, 3.0, 'Enrolled', '2026-01-04 09:00:00', 2, '2026-01-04 10:00:00'),
  (3, 'ENR-2026-1-00001', 1, 3, 1, 2, 24.0, 6.0, 'Enrolled', '2026-08-05 09:30:00', 2, '2026-08-05 11:00:00'),
  (4, 'ENR-2026-1-00002', 2, 3, 2, 1, 24.0, 9.0, 'Enrolled', '2026-08-06 13:00:00', 2, '2026-08-06 14:00:00')
ON DUPLICATE KEY UPDATE `total_enrolled_units` = VALUES(`total_enrolled_units`);

INSERT INTO `enrollment_items` (`id`, `enrollment_id`, `subject_offering_id`, `subject_id`, `units_snapshot`, `item_status`) VALUES
  -- Juan's past terms
  (1, 1, 1, 1, 3.0, 'Enrolled'), -- IT101
  (2, 1, 2, 2, 3.0, 'Enrolled'), -- IT102
  (3, 2, 3, 3, 3.0, 'Enrolled'), -- IT103
  -- Juan's current term (2nd year)
  (4, 3, 7, 4, 3.0, 'Enrolled'), -- IT201
  (5, 3, 8, 5, 3.0, 'Enrolled'), -- IT202
  -- Maria's current term (1st year)
  (6, 4, 4, 1, 3.0, 'Enrolled'), -- IT101
  (7, 4, 5, 2, 3.0, 'Enrolled'), -- IT102
  (8, 4, 6, 6, 3.0, 'Enrolled')  -- GE101
ON DUPLICATE KEY UPDATE `item_status` = VALUES(`item_status`);

-- Juan's historical validated grades (allows prerequisite validation for IT201 & IT202)
INSERT INTO `grades`
  (`enrollment_item_id`, `midterm_percentage`, `final_term_percentage`, `computed_percentage`, `final_grade_code`, `grade_point`, `remarks`, `validation_status`, `encoded_by_faculty_id`, `encoded_at`, `validated_by_user_id`, `validated_at`)
VALUES
  (1, 92.00, 95.00, 93.50, '1.50', 1.50, 'Passed', 'Locked', 2, '2025-12-20 14:00:00', 2, '2025-12-22 09:00:00'),
  (2, 89.00, 91.00, 90.00, '1.75', 1.75, 'Passed', 'Locked', 2, '2025-12-20 14:05:00', 2, '2025-12-22 09:00:00'),
  (3, 94.00, 96.00, 95.00, '1.25', 1.25, 'Passed', 'Locked', 1, '2026-05-25 11:00:00', 2, '2026-05-26 10:00:00')
ON DUPLICATE KEY UPDATE `final_grade_code` = VALUES(`final_grade_code`);

-- ============================================================================
-- VERIFICATION QUERIES (Uncomment to test in phpMyAdmin)
-- ============================================================================
-- 1) View all subject offerings with availability & formatted schedules:
--    SELECT * FROM vw_offering_availability;
--
-- 2) View per-term GWA and units earned:
--    SELECT * FROM vw_student_term_gwa;
--
-- 3) View cumulative GWA across all terms:
--    SELECT * FROM vw_student_cumulative_gwa;
