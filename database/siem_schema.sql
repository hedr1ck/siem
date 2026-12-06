-- ============================================================================
-- Student Information and Enrollment Management System (SIEM)
-- Database Schema (3NF Normalized)
-- Target DBMS: MariaDB 10.4+ (XAMPP) & MySQL 8.0+
-- Character Set: utf8mb4 / Collation: utf8mb4_unicode_ci
-- Grading Policy: Philippine College Scale (1.00 - 3.00 Passing, 5.00 Failed, INC/DRP/W)
-- ============================================================================

SET NAMES utf8mb4;
SET FOREIGN_KEY_CHECKS = 0;

CREATE DATABASE IF NOT EXISTS `siem_db`
  CHARACTER SET utf8mb4
  COLLATE utf8mb4_unicode_ci;

USE `siem_db`;

-- ============================================================================
-- 1. AUTHENTICATION, RBAC & SYSTEM CONFIGURATION
-- Intended Roles:
--   1. System Administrator
--   2. Registrar
--   3. Admission Officer
--   4. Faculty
--   5. Student
--   6. Department Chairperson
-- ============================================================================

CREATE TABLE IF NOT EXISTS `roles` (
  `id`          TINYINT UNSIGNED NOT NULL AUTO_INCREMENT,
  `code`        VARCHAR(50)      NOT NULL,
  `name`        VARCHAR(100)     NOT NULL,
  `description` VARCHAR(255)     NULL,
  `created_at`  DATETIME         NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_roles_code` (`code`),
  UNIQUE KEY `uq_roles_name` (`name`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `users` (
  `id`                    BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
  `username`              VARCHAR(80)     NOT NULL,
  `email`                 VARCHAR(191)    NOT NULL,
  `password_hash`         VARCHAR(255)    NOT NULL,
  `first_name`            VARCHAR(100)    NOT NULL,
  `middle_name`           VARCHAR(100)    NULL,
  `last_name`             VARCHAR(100)    NOT NULL,
  `suffix`                VARCHAR(20)     NULL,
  `contact_number`        VARCHAR(30)     NULL,
  `is_active`             TINYINT(1)      NOT NULL DEFAULT 1,
  `must_change_password`  TINYINT(1)      NOT NULL DEFAULT 0,
  `failed_login_attempts` TINYINT UNSIGNED NOT NULL DEFAULT 0,
  `lockout_until`         DATETIME        NULL,
  `last_login_at`         DATETIME        NULL,
  `created_at`            DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `updated_at`            DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_users_username` (`username`),
  UNIQUE KEY `uq_users_email` (`email`),
  KEY `idx_users_name` (`last_name`, `first_name`),
  KEY `idx_users_active` (`is_active`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `user_roles` (
  `user_id`     BIGINT UNSIGNED  NOT NULL,
  `role_id`     TINYINT UNSIGNED NOT NULL,
  `assigned_at` DATETIME         NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `assigned_by` BIGINT UNSIGNED  NULL,
  PRIMARY KEY (`user_id`, `role_id`),
  KEY `idx_user_roles_role` (`role_id`),
  KEY `idx_user_roles_assigned_by` (`assigned_by`),
  CONSTRAINT `fk_user_roles_user`        FOREIGN KEY (`user_id`)     REFERENCES `users` (`id`) ON DELETE CASCADE  ON UPDATE CASCADE,
  CONSTRAINT `fk_user_roles_role`        FOREIGN KEY (`role_id`)     REFERENCES `roles` (`id`) ON DELETE RESTRICT ON UPDATE CASCADE,
  CONSTRAINT `fk_user_roles_assigned_by` FOREIGN KEY (`assigned_by`) REFERENCES `users` (`id`) ON DELETE SET NULL ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `system_settings` (
  `setting_key`   VARCHAR(100)    NOT NULL,
  `setting_value` TEXT            NOT NULL,
  `description`   VARCHAR(255)    NULL,
  `updated_by`    BIGINT UNSIGNED NULL,
  `updated_at`    DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (`setting_key`),
  KEY `idx_system_settings_updated_by` (`updated_by`),
  CONSTRAINT `fk_system_settings_user` FOREIGN KEY (`updated_by`) REFERENCES `users` (`id`) ON DELETE SET NULL ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `audit_logs` (
  `id`          BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
  `user_id`     BIGINT UNSIGNED NULL,
  `action`      VARCHAR(100)    NOT NULL,
  `entity_name` VARCHAR(100)    NOT NULL,
  `entity_id`   VARCHAR(64)     NULL,
  `details`     TEXT            NULL,
  `ip_address`  VARCHAR(45)     NULL,
  `created_at`  DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`),
  KEY `idx_audit_logs_user` (`user_id`),
  KEY `idx_audit_logs_entity` (`entity_name`, `entity_id`),
  KEY `idx_audit_logs_created_at` (`created_at`),
  CONSTRAINT `fk_audit_logs_user` FOREIGN KEY (`user_id`) REFERENCES `users` (`id`) ON DELETE SET NULL ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- ============================================================================
-- 2. DEPARTMENTS, FACULTY & ACADEMIC PROGRAMS (CURRICULUM VERSIONING)
-- ============================================================================

CREATE TABLE IF NOT EXISTS `departments` (
  `id`                  INT UNSIGNED    NOT NULL AUTO_INCREMENT,
  `department_code`     VARCHAR(20)     NOT NULL,
  `department_name`     VARCHAR(150)    NOT NULL,
  `chairperson_user_id` BIGINT UNSIGNED NULL,
  `is_active`           TINYINT(1)      NOT NULL DEFAULT 1,
  `created_at`          DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `updated_at`          DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_departments_code` (`department_code`),
  UNIQUE KEY `uq_departments_name` (`department_name`),
  KEY `idx_departments_chairperson` (`chairperson_user_id`),
  CONSTRAINT `fk_departments_chairperson` FOREIGN KEY (`chairperson_user_id`) REFERENCES `users` (`id`) ON DELETE SET NULL ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `faculty_profiles` (
  `id`                BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
  `user_id`           BIGINT UNSIGNED NOT NULL,
  `employee_number`   VARCHAR(30)     NOT NULL,
  `department_id`     INT UNSIGNED    NOT NULL,
  `academic_rank`     VARCHAR(80)     NULL,
  `employment_status` ENUM('Full-Time', 'Part-Time', 'Visiting', 'Inactive') NOT NULL DEFAULT 'Full-Time',
  `created_at`        DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `updated_at`        DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_faculty_user` (`user_id`),
  UNIQUE KEY `uq_faculty_emp_no` (`employee_number`),
  KEY `idx_faculty_department` (`department_id`),
  CONSTRAINT `fk_faculty_user`       FOREIGN KEY (`user_id`)       REFERENCES `users` (`id`)       ON DELETE RESTRICT ON UPDATE CASCADE,
  CONSTRAINT `fk_faculty_department` FOREIGN KEY (`department_id`) REFERENCES `departments` (`id`) ON DELETE RESTRICT ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `academic_programs` (
  `id`               INT UNSIGNED NOT NULL AUTO_INCREMENT,
  `department_id`    INT UNSIGNED NOT NULL,
  `program_code`     VARCHAR(20)  NOT NULL,
  `program_name`     VARCHAR(150) NOT NULL,
  `degree_level`     ENUM('Certificate', 'Associate', 'Bachelor', 'Master', 'Doctorate') NOT NULL DEFAULT 'Bachelor',
  `duration_years`   TINYINT UNSIGNED NOT NULL DEFAULT 4,
  `is_active`        TINYINT(1)   NOT NULL DEFAULT 1,
  `created_at`       DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `updated_at`       DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_programs_code` (`program_code`),
  KEY `idx_programs_department` (`department_id`),
  CONSTRAINT `fk_programs_department` FOREIGN KEY (`department_id`) REFERENCES `departments` (`id`) ON DELETE RESTRICT ON UPDATE CASCADE,
  CONSTRAINT `chk_programs_duration`  CHECK (`duration_years` BETWEEN 1 AND 10)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- Preserves historical curricula when programs are updated
CREATE TABLE IF NOT EXISTS `curricula` (
  `id`                      INT UNSIGNED     NOT NULL AUTO_INCREMENT,
  `academic_program_id`     INT UNSIGNED     NOT NULL,
  `curriculum_code`         VARCHAR(40)      NOT NULL,
  `effective_academic_year` VARCHAR(20)      NOT NULL,
  `version_number`          SMALLINT UNSIGNED NOT NULL DEFAULT 1,
  `description`             VARCHAR(255)     NULL,
  `total_required_units`    DECIMAL(5,1)     NOT NULL DEFAULT 0.0,
  `is_active`               TINYINT(1)       NOT NULL DEFAULT 1,
  `created_by`              BIGINT UNSIGNED  NULL,
  `created_at`              DATETIME         NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `updated_at`              DATETIME         NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_curricula_code` (`curriculum_code`),
  UNIQUE KEY `uq_curricula_id_program` (`id`, `academic_program_id`),
  UNIQUE KEY `uq_curricula_program_version` (`academic_program_id`, `version_number`),
  KEY `idx_curricula_program_active` (`academic_program_id`, `is_active`),
  KEY `idx_curricula_created_by` (`created_by`),
  CONSTRAINT `fk_curricula_program`    FOREIGN KEY (`academic_program_id`) REFERENCES `academic_programs` (`id`) ON DELETE RESTRICT ON UPDATE CASCADE,
  CONSTRAINT `fk_curricula_created_by` FOREIGN KEY (`created_by`)          REFERENCES `users` (`id`)             ON DELETE SET NULL ON UPDATE CASCADE,
  CONSTRAINT `chk_curricula_units`     CHECK (`total_required_units` >= 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `subjects` (
  `id`            INT UNSIGNED NOT NULL AUTO_INCREMENT,
  `subject_code`  VARCHAR(30)  NOT NULL,
  `subject_title` VARCHAR(180) NOT NULL,
  `description`   TEXT         NULL,
  `lecture_units` DECIMAL(3,1) NOT NULL DEFAULT 3.0,
  `lab_units`     DECIMAL(3,1) NOT NULL DEFAULT 0.0,
  `total_units`   DECIMAL(3,1) NOT NULL DEFAULT 3.0,
  `is_active`     TINYINT(1)   NOT NULL DEFAULT 1,
  `created_at`    DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `updated_at`    DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_subjects_code` (`subject_code`),
  KEY `idx_subjects_title` (`subject_title`),
  CONSTRAINT `chk_subjects_units` CHECK (`lecture_units` >= 0 AND `lab_units` >= 0 AND `total_units` = (`lecture_units` + `lab_units`))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `curriculum_subjects` (
  `id`                     BIGINT UNSIGNED  NOT NULL AUTO_INCREMENT,
  `curriculum_id`          INT UNSIGNED     NOT NULL,
  `subject_id`             INT UNSIGNED     NOT NULL,
  `recommended_year_level` TINYINT UNSIGNED NOT NULL,
  `recommended_semester`   ENUM('1st Semester', '2nd Semester', 'Summer') NOT NULL,
  `is_elective`            TINYINT(1)       NOT NULL DEFAULT 0,
  `created_at`             DATETIME         NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_curriculum_subject` (`curriculum_id`, `subject_id`),
  KEY `idx_curriculum_subjects_lookup` (`curriculum_id`, `recommended_year_level`, `recommended_semester`),
  KEY `idx_curriculum_subjects_subject` (`subject_id`),
  CONSTRAINT `fk_curr_subj_curriculum` FOREIGN KEY (`curriculum_id`) REFERENCES `curricula` (`id`) ON DELETE RESTRICT ON UPDATE CASCADE,
  CONSTRAINT `fk_curr_subj_subject`    FOREIGN KEY (`subject_id`)    REFERENCES `subjects` (`id`)  ON DELETE RESTRICT ON UPDATE CASCADE,
  CONSTRAINT `chk_curr_subj_year`      CHECK (`recommended_year_level` BETWEEN 1 AND 6)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- Scoped per curriculum so prerequisite changes do not break historical curriculum versions
CREATE TABLE IF NOT EXISTS `subject_prerequisites` (
  `id`                      BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
  `curriculum_id`           INT UNSIGNED    NOT NULL,
  `subject_id`              INT UNSIGNED    NOT NULL,
  `prerequisite_subject_id` INT UNSIGNED    NOT NULL,
  `requirement_type`        ENUM('Prerequisite', 'Corequisite') NOT NULL DEFAULT 'Prerequisite',
  `min_passing_grade`       DECIMAL(3,2)    NOT NULL DEFAULT 3.00,
  `created_at`              DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_subj_prereq` (`curriculum_id`, `subject_id`, `prerequisite_subject_id`),
  KEY `idx_subj_prereq_target` (`curriculum_id`, `subject_id`),
  KEY `idx_subj_prereq_required` (`prerequisite_subject_id`),
  CONSTRAINT `fk_prereq_curriculum` FOREIGN KEY (`curriculum_id`)           REFERENCES `curricula` (`id`) ON DELETE CASCADE  ON UPDATE CASCADE,
  CONSTRAINT `fk_prereq_subject`    FOREIGN KEY (`subject_id`)              REFERENCES `subjects` (`id`)  ON DELETE RESTRICT ON UPDATE CASCADE,
  CONSTRAINT `fk_prereq_required`   FOREIGN KEY (`prerequisite_subject_id`) REFERENCES `subjects` (`id`)  ON DELETE RESTRICT ON UPDATE CASCADE,
  CONSTRAINT `chk_prereq_not_self`  CHECK (`subject_id` <> `prerequisite_subject_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- ============================================================================
-- 3. STUDENT REGISTRATION, PROFILING & ADMISSION DOCUMENTS
-- ============================================================================

CREATE TABLE IF NOT EXISTS `students` (
  `id`                     BIGINT UNSIGNED  NOT NULL AUTO_INCREMENT,
  `user_id`                BIGINT UNSIGNED  NOT NULL,
  `student_number`         VARCHAR(30)      NOT NULL,
  `academic_program_id`    INT UNSIGNED     NOT NULL,
  `curriculum_id`          INT UNSIGNED     NOT NULL,
  `year_level`             TINYINT UNSIGNED NOT NULL DEFAULT 1,
  `classification`         ENUM('Freshman', 'Transferee', 'Continuing', 'Graduating', 'Graduated') NOT NULL DEFAULT 'Freshman',
  `academic_standing`      ENUM('Regular', 'Irregular', 'Probation', 'Dismissed', 'Graduated')      NOT NULL DEFAULT 'Regular',
  `date_of_birth`          DATE             NOT NULL,
  `sex`                    ENUM('Male', 'Female', 'Prefer not to say') NOT NULL,
  `civil_status`           ENUM('Single', 'Married', 'Widowed', 'Separated') NOT NULL DEFAULT 'Single',
  `nationality`            VARCHAR(80)      NOT NULL DEFAULT 'Filipino',
  `home_address`           VARCHAR(255)     NOT NULL,
  `guardian_name`          VARCHAR(150)     NULL,
  `guardian_contact`       VARCHAR(30)      NULL,
  `previous_school`        VARCHAR(180)     NULL,
  `previous_school_year`   VARCHAR(20)      NULL,
  `admission_date`         DATE             NOT NULL,
  `registered_by_user_id`  BIGINT UNSIGNED  NULL,
  `created_at`             DATETIME         NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `updated_at`             DATETIME         NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_students_user` (`user_id`),
  UNIQUE KEY `uq_students_number` (`student_number`),
  KEY `idx_students_program_curriculum` (`academic_program_id`, `curriculum_id`),
  KEY `idx_students_classification` (`classification`, `academic_standing`),
  KEY `idx_students_registered_by` (`registered_by_user_id`),
  CONSTRAINT `fk_students_user`               FOREIGN KEY (`user_id`)                             REFERENCES `users` (`id`)                                   ON DELETE RESTRICT ON UPDATE CASCADE,
  CONSTRAINT `fk_students_program_curriculum` FOREIGN KEY (`curriculum_id`, `academic_program_id`) REFERENCES `curricula` (`id`, `academic_program_id`)       ON DELETE RESTRICT ON UPDATE CASCADE,
  CONSTRAINT `fk_students_registered_by`      FOREIGN KEY (`registered_by_user_id`)               REFERENCES `users` (`id`)                                   ON DELETE SET NULL ON UPDATE CASCADE,
  CONSTRAINT `chk_students_year_level`   CHECK (`year_level` BETWEEN 1 AND 6)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `student_documents` (
  `id`                  BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
  `student_id`          BIGINT UNSIGNED NOT NULL,
  `document_type`       ENUM(
                          'Birth Certificate',
                          'Valid ID',
                          'Form 138 / Report Card',
                          'Certificate of Good Moral',
                          'Transcript of Records',
                          'Honorable Dismissal',
                          'ID Photo',
                          'Other'
                        ) NOT NULL,
  `original_file_name`  VARCHAR(255)    NOT NULL,
  `stored_file_path`    VARCHAR(500)    NOT NULL,
  `mime_type`           VARCHAR(100)    NOT NULL,
  `file_size_bytes`     INT UNSIGNED    NOT NULL,
  `sha256_hash`         CHAR(64)        NULL,
  `verification_status` ENUM('Pending', 'Verified', 'Rejected') NOT NULL DEFAULT 'Pending',
  `verified_by_user_id` BIGINT UNSIGNED NULL,
  `verified_at`         DATETIME        NULL,
  `remarks`             VARCHAR(255)    NULL,
  `uploaded_at`         DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`),
  KEY `idx_student_docs_student` (`student_id`, `document_type`),
  KEY `idx_student_docs_status` (`verification_status`),
  KEY `idx_student_docs_verified_by` (`verified_by_user_id`),
  CONSTRAINT `fk_student_docs_student`     FOREIGN KEY (`student_id`)          REFERENCES `students` (`id`) ON DELETE RESTRICT ON UPDATE CASCADE,
  CONSTRAINT `fk_student_docs_verified_by` FOREIGN KEY (`verified_by_user_id`) REFERENCES `users` (`id`)    ON DELETE SET NULL ON UPDATE CASCADE,
  CONSTRAINT `chk_student_docs_size`       CHECK (`file_size_bytes` > 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- ============================================================================
-- 4. ACADEMIC TERMS, ROOMS, SECTIONS & SUBJECT OFFERINGS
-- ============================================================================

CREATE TABLE IF NOT EXISTS `academic_terms` (
  `id`                INT UNSIGNED NOT NULL AUTO_INCREMENT,
  `school_year`       VARCHAR(20)  NOT NULL,
  `semester`          ENUM('1st Semester', '2nd Semester', 'Summer') NOT NULL,
  `start_date`        DATE         NOT NULL,
  `end_date`          DATE         NOT NULL,
  `enrollment_start`  DATETIME     NOT NULL,
  `enrollment_end`    DATETIME     NOT NULL,
  `default_max_units` DECIMAL(4,1) NOT NULL DEFAULT 24.0,
  `is_current`        TINYINT(1)   NOT NULL DEFAULT 0,
  `status`            ENUM('Upcoming', 'Open for Enrollment', 'Ongoing', 'Completed', 'Closed') NOT NULL DEFAULT 'Upcoming',
  `created_at`        DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `updated_at`        DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_academic_terms_sy_sem` (`school_year`, `semester`),
  KEY `idx_academic_terms_current` (`is_current`, `status`),
  CONSTRAINT `chk_terms_dates`      CHECK (`start_date` < `end_date`),
  CONSTRAINT `chk_terms_enrollment` CHECK (`enrollment_start` < `enrollment_end`),
  CONSTRAINT `chk_terms_max_units`  CHECK (`default_max_units` > 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `rooms` (
  `id`        INT UNSIGNED      NOT NULL AUTO_INCREMENT,
  `room_code` VARCHAR(30)       NOT NULL,
  `building`  VARCHAR(100)      NOT NULL,
  `floor`     VARCHAR(20)       NULL,
  `capacity`  SMALLINT UNSIGNED NOT NULL DEFAULT 40,
  `room_type` ENUM('Lecture', 'Computer Lab', 'Science Lab', 'Auditorium', 'Online') NOT NULL DEFAULT 'Lecture',
  `is_active` TINYINT(1)        NOT NULL DEFAULT 1,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_rooms_code` (`room_code`),
  CONSTRAINT `chk_rooms_capacity` CHECK (`capacity` > 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `sections` (
  `id`                  BIGINT UNSIGNED  NOT NULL AUTO_INCREMENT,
  `section_code`        VARCHAR(40)      NOT NULL,
  `academic_program_id` INT UNSIGNED     NOT NULL,
  `academic_term_id`    INT UNSIGNED     NOT NULL,
  `year_level`          TINYINT UNSIGNED NOT NULL,
  `adviser_faculty_id`  BIGINT UNSIGNED  NULL,
  `is_active`           TINYINT(1)       NOT NULL DEFAULT 1,
  `created_at`          DATETIME         NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_sections_term_code` (`academic_term_id`, `section_code`),
  KEY `idx_sections_program_year` (`academic_program_id`, `year_level`),
  KEY `idx_sections_adviser` (`adviser_faculty_id`),
  CONSTRAINT `fk_sections_program` FOREIGN KEY (`academic_program_id`) REFERENCES `academic_programs` (`id`) ON DELETE RESTRICT ON UPDATE CASCADE,
  CONSTRAINT `fk_sections_term`    FOREIGN KEY (`academic_term_id`)    REFERENCES `academic_terms` (`id`)    ON DELETE RESTRICT ON UPDATE CASCADE,
  CONSTRAINT `fk_sections_adviser` FOREIGN KEY (`adviser_faculty_id`)  REFERENCES `faculty_profiles` (`id`)  ON DELETE SET NULL ON UPDATE CASCADE,
  CONSTRAINT `chk_sections_year`   CHECK (`year_level` BETWEEN 1 AND 6)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `subject_offerings` (
  `id`               BIGINT UNSIGNED   NOT NULL AUTO_INCREMENT,
  `academic_term_id` INT UNSIGNED      NOT NULL,
  `subject_id`       INT UNSIGNED      NOT NULL,
  `section_id`       BIGINT UNSIGNED   NOT NULL,
  `faculty_id`       BIGINT UNSIGNED   NULL,
  `max_capacity`     SMALLINT UNSIGNED NOT NULL DEFAULT 40,
  `enrolled_count`   SMALLINT UNSIGNED NOT NULL DEFAULT 0,
  `status`           ENUM('Open', 'Full', 'Closed', 'Cancelled') NOT NULL DEFAULT 'Open',
  `created_by`       BIGINT UNSIGNED   NULL,
  `created_at`       DATETIME          NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `updated_at`       DATETIME          NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_offering_id_subject` (`id`, `subject_id`),
  UNIQUE KEY `uq_offering_term_subject_section` (`academic_term_id`, `subject_id`, `section_id`),
  KEY `idx_offerings_term_status` (`academic_term_id`, `status`),
  KEY `idx_offerings_faculty` (`faculty_id`, `academic_term_id`),
  KEY `idx_offerings_subject` (`subject_id`),
  KEY `idx_offerings_section` (`section_id`),
  KEY `idx_offerings_created_by` (`created_by`),
  CONSTRAINT `fk_offerings_term`       FOREIGN KEY (`academic_term_id`) REFERENCES `academic_terms` (`id`)   ON DELETE RESTRICT ON UPDATE CASCADE,
  CONSTRAINT `fk_offerings_subject`    FOREIGN KEY (`subject_id`)       REFERENCES `subjects` (`id`)         ON DELETE RESTRICT ON UPDATE CASCADE,
  CONSTRAINT `fk_offerings_section`    FOREIGN KEY (`section_id`)       REFERENCES `sections` (`id`)         ON DELETE RESTRICT ON UPDATE CASCADE,
  CONSTRAINT `fk_offerings_faculty`    FOREIGN KEY (`faculty_id`)       REFERENCES `faculty_profiles` (`id`) ON DELETE SET NULL ON UPDATE CASCADE,
  CONSTRAINT `fk_offerings_created_by` FOREIGN KEY (`created_by`)       REFERENCES `users` (`id`)            ON DELETE SET NULL ON UPDATE CASCADE,
  CONSTRAINT `chk_offerings_capacity`  CHECK (`max_capacity` > 0 AND `enrolled_count` <= `max_capacity`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- Supports multi-day meeting slots (e.g., Mon/Wed Lecture + Fri Lab) and fast conflict detection
CREATE TABLE IF NOT EXISTS `offering_schedules` (
  `id`                  BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
  `subject_offering_id` BIGINT UNSIGNED NOT NULL,
  `room_id`             INT UNSIGNED    NOT NULL,
  `day_of_week`         ENUM('Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun') NOT NULL,
  `start_time`          TIME            NOT NULL,
  `end_time`            TIME            NOT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_offering_schedule_slot` (`subject_offering_id`, `day_of_week`, `start_time`, `end_time`),
  KEY `idx_schedules_room_time` (`room_id`, `day_of_week`, `start_time`, `end_time`),
  KEY `idx_schedules_offering` (`subject_offering_id`),
  CONSTRAINT `fk_schedules_offering` FOREIGN KEY (`subject_offering_id`) REFERENCES `subject_offerings` (`id`) ON DELETE CASCADE  ON UPDATE CASCADE,
  CONSTRAINT `fk_schedules_room`     FOREIGN KEY (`room_id`)             REFERENCES `rooms` (`id`)             ON DELETE RESTRICT ON UPDATE CASCADE,
  CONSTRAINT `chk_schedules_time`    CHECK (`start_time` < `end_time`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- ============================================================================
-- 5. ONLINE ENROLLMENT PROCESSING
-- ============================================================================

CREATE TABLE IF NOT EXISTS `enrollments` (
  `id`                   BIGINT UNSIGNED  NOT NULL AUTO_INCREMENT,
  `enrollment_reference` VARCHAR(40)      NOT NULL,
  `student_id`           BIGINT UNSIGNED  NOT NULL,
  `academic_term_id`     INT UNSIGNED     NOT NULL,
  `curriculum_id`        INT UNSIGNED     NOT NULL,
  `year_level_snapshot`  TINYINT UNSIGNED NOT NULL,
  `max_allowed_units`    DECIMAL(4,1)     NOT NULL DEFAULT 24.0,
  `total_enrolled_units` DECIMAL(4,1)     NOT NULL DEFAULT 0.0,
  `status`               ENUM('Draft', 'Pending Validation', 'Enrolled', 'Cancelled', 'Dropped') NOT NULL DEFAULT 'Draft',
  `submitted_at`         DATETIME         NULL,
  `validated_by_user_id` BIGINT UNSIGNED  NULL,
  `validated_at`         DATETIME         NULL,
  `remarks`              VARCHAR(255)     NULL,
  `created_at`           DATETIME         NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `updated_at`           DATETIME         NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_enrollments_ref` (`enrollment_reference`),
  UNIQUE KEY `uq_enrollments_student_term` (`student_id`, `academic_term_id`),
  KEY `idx_enrollments_term_status` (`academic_term_id`, `status`),
  KEY `idx_enrollments_curriculum` (`curriculum_id`),
  KEY `idx_enrollments_validated_by` (`validated_by_user_id`),
  CONSTRAINT `fk_enrollments_student`      FOREIGN KEY (`student_id`)           REFERENCES `students` (`id`)       ON DELETE RESTRICT ON UPDATE CASCADE,
  CONSTRAINT `fk_enrollments_term`         FOREIGN KEY (`academic_term_id`)     REFERENCES `academic_terms` (`id`) ON DELETE RESTRICT ON UPDATE CASCADE,
  CONSTRAINT `fk_enrollments_curriculum`   FOREIGN KEY (`curriculum_id`)        REFERENCES `curricula` (`id`)      ON DELETE RESTRICT ON UPDATE CASCADE,
  CONSTRAINT `fk_enrollments_validated_by` FOREIGN KEY (`validated_by_user_id`) REFERENCES `users` (`id`)          ON DELETE SET NULL ON UPDATE CASCADE,
  CONSTRAINT `chk_enrollments_units`       CHECK (`total_enrolled_units` >= 0 AND `total_enrolled_units` <= `max_allowed_units`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `enrollment_items` (
  `id`                  BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
  `enrollment_id`       BIGINT UNSIGNED NOT NULL,
  `subject_offering_id` BIGINT UNSIGNED NOT NULL,
  `subject_id`          INT UNSIGNED    NOT NULL,
  `units_snapshot`      DECIMAL(3,1)    NOT NULL,
  `item_status`         ENUM('Enrolled', 'Dropped', 'Withdrawn') NOT NULL DEFAULT 'Enrolled',
  `enrolled_at`         DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `dropped_at`          DATETIME        NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_enrollment_item_offering` (`enrollment_id`, `subject_offering_id`),
  UNIQUE KEY `uq_enrollment_item_subject`  (`enrollment_id`, `subject_id`),
  KEY `idx_enrollment_items_offering` (`subject_offering_id`, `item_status`),
  KEY `idx_enrollment_items_subject` (`subject_id`),
  CONSTRAINT `fk_enroll_items_enrollment`      FOREIGN KEY (`enrollment_id`)                    REFERENCES `enrollments` (`id`)                     ON DELETE RESTRICT ON UPDATE CASCADE,
  CONSTRAINT `fk_enroll_items_offering_subject` FOREIGN KEY (`subject_offering_id`, `subject_id`) REFERENCES `subject_offerings` (`id`, `subject_id`) ON DELETE RESTRICT ON UPDATE CASCADE,
  CONSTRAINT `chk_enroll_items_units`          CHECK (`units_snapshot` >= 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- ============================================================================
-- 6. GRADE MANAGEMENT, PHILIPPINE GRADING POLICY & ACADEMIC RECORDS
-- ============================================================================

CREATE TABLE IF NOT EXISTS `grading_policies` (
  `id`             SMALLINT UNSIGNED NOT NULL AUTO_INCREMENT,
  `policy_code`    VARCHAR(30)       NOT NULL DEFAULT 'PH-COLLEGE-2026',
  `grade_code`     VARCHAR(10)       NOT NULL,
  `grade_point`    DECIMAL(3,2)      NULL,
  `min_percentage` DECIMAL(5,2)      NULL,
  `max_percentage` DECIMAL(5,2)      NULL,
  `description`    VARCHAR(100)      NOT NULL,
  `is_passing`     TINYINT(1)        NOT NULL DEFAULT 0,
  `counts_in_gwa`  TINYINT(1)        NOT NULL DEFAULT 1,
  `is_active`      TINYINT(1)        NOT NULL DEFAULT 1,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_grading_policy_code` (`policy_code`, `grade_code`),
  KEY `idx_grading_policies_active` (`is_active`, `grade_point`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `grades` (
  `id`                    BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
  `enrollment_item_id`    BIGINT UNSIGNED NOT NULL,
  `midterm_percentage`    DECIMAL(5,2)    NULL,
  `final_term_percentage` DECIMAL(5,2)    NULL,
  `computed_percentage`   DECIMAL(5,2)    NULL,
  `final_grade_code`      VARCHAR(10)     NULL,
  `grade_point`           DECIMAL(3,2)    NULL,
  `remarks`               ENUM('In Progress', 'Passed', 'Failed', 'INC', 'DRP', 'W') NOT NULL DEFAULT 'In Progress',
  `validation_status`     ENUM('Draft', 'Submitted', 'Validated', 'Locked') NOT NULL DEFAULT 'Draft',
  `encoded_by_faculty_id` BIGINT UNSIGNED NULL,
  `encoded_at`            DATETIME        NULL,
  `validated_by_user_id`  BIGINT UNSIGNED NULL,
  `validated_at`          DATETIME        NULL,
  `created_at`            DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `updated_at`            DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_grades_enrollment_item` (`enrollment_item_id`),
  KEY `idx_grades_validation_status` (`validation_status`),
  KEY `idx_grades_encoded_by` (`encoded_by_faculty_id`),
  KEY `idx_grades_validated_by` (`validated_by_user_id`),
  CONSTRAINT `fk_grades_enrollment_item` FOREIGN KEY (`enrollment_item_id`)    REFERENCES `enrollment_items` (`id`) ON DELETE RESTRICT ON UPDATE CASCADE,
  CONSTRAINT `fk_grades_faculty`         FOREIGN KEY (`encoded_by_faculty_id`) REFERENCES `faculty_profiles` (`id`) ON DELETE SET NULL ON UPDATE CASCADE,
  CONSTRAINT `fk_grades_validated_by`    FOREIGN KEY (`validated_by_user_id`)  REFERENCES `users` (`id`)            ON DELETE SET NULL ON UPDATE CASCADE,
  CONSTRAINT `chk_grades_percentages`    CHECK (
    (`midterm_percentage` IS NULL OR (`midterm_percentage` BETWEEN 0 AND 100)) AND
    (`final_term_percentage` IS NULL OR (`final_term_percentage` BETWEEN 0 AND 100)) AND
    (`computed_percentage` IS NULL OR (`computed_percentage` BETWEEN 0 AND 100))
  )
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- Immutable history of every grade submission, correction, or INC completion
CREATE TABLE IF NOT EXISTS `grade_audit_logs` (
  `id`                 BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
  `grade_id`           BIGINT UNSIGNED NOT NULL,
  `old_grade_code`     VARCHAR(10)     NULL,
  `new_grade_code`     VARCHAR(10)     NULL,
  `old_remarks`        VARCHAR(30)     NULL,
  `new_remarks`        VARCHAR(30)     NULL,
  `change_reason`      VARCHAR(255)    NOT NULL,
  `changed_by_user_id` BIGINT UNSIGNED NOT NULL,
  `changed_at`         DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`),
  KEY `idx_grade_audit_grade` (`grade_id`, `changed_at`),
  KEY `idx_grade_audit_user` (`changed_by_user_id`),
  CONSTRAINT `fk_grade_audit_grade` FOREIGN KEY (`grade_id`)           REFERENCES `grades` (`id`) ON DELETE RESTRICT ON UPDATE CASCADE,
  CONSTRAINT `fk_grade_audit_user`  FOREIGN KEY (`changed_by_user_id`) REFERENCES `users` (`id`)  ON DELETE RESTRICT ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- ============================================================================
-- 7. REPORTING & ACADEMIC SUMMARY VIEWS
-- ============================================================================

-- Per-Term GWA & Units Summary (Philippine Weighted GWA; excludes INC/DRP/W)
CREATE OR REPLACE VIEW `vw_student_term_gwa` AS
SELECT
  s.`id`                                                                 AS `student_id`,
  s.`student_number`,
  CONCAT(u.`last_name`, ', ', u.`first_name`)                            AS `student_name`,
  ap.`program_code`,
  e.`academic_term_id`,
  term.`school_year`,
  term.`semester`,
  SUM(CASE WHEN ei.`item_status` = 'Enrolled' THEN ei.`units_snapshot` ELSE 0 END) AS `units_attempted`,
  SUM(CASE WHEN g.`remarks` = 'Passed' AND g.`validation_status` IN ('Validated', 'Locked')
           THEN ei.`units_snapshot` ELSE 0 END)                          AS `units_earned`,
  ROUND(
    SUM(CASE WHEN g.`grade_point` IS NOT NULL AND g.`validation_status` IN ('Validated', 'Locked')
             THEN g.`grade_point` * ei.`units_snapshot` ELSE 0 END)
    / NULLIF(
        SUM(CASE WHEN g.`grade_point` IS NOT NULL AND g.`validation_status` IN ('Validated', 'Locked')
                 THEN ei.`units_snapshot` ELSE 0 END),
        0
      ),
    4
  )                                                                      AS `term_gwa`
FROM `enrollments` e
INNER JOIN `students` s           ON s.`id` = e.`student_id`
INNER JOIN `users` u              ON u.`id` = s.`user_id`
INNER JOIN `academic_programs` ap ON ap.`id` = s.`academic_program_id`
INNER JOIN `academic_terms` term  ON term.`id` = e.`academic_term_id`
LEFT JOIN  `enrollment_items` ei  ON ei.`enrollment_id` = e.`id`
LEFT JOIN  `grades` g             ON g.`enrollment_item_id` = ei.`id`
WHERE e.`status` = 'Enrolled'
GROUP BY
  s.`id`, s.`student_number`, u.`last_name`, u.`first_name`,
  ap.`program_code`, e.`academic_term_id`, term.`school_year`, term.`semester`;

-- Cumulative GWA across all validated/locked academic terms
CREATE OR REPLACE VIEW `vw_student_cumulative_gwa` AS
SELECT
  s.`id`                                                                 AS `student_id`,
  s.`student_number`,
  CONCAT(u.`last_name`, ', ', u.`first_name`)                            AS `student_name`,
  ap.`program_code`,
  s.`classification`,
  s.`academic_standing`,
  SUM(CASE WHEN g.`remarks` = 'Passed' AND g.`validation_status` IN ('Validated', 'Locked')
           THEN ei.`units_snapshot` ELSE 0 END)                          AS `total_units_earned`,
  ROUND(
    SUM(CASE WHEN g.`grade_point` IS NOT NULL AND g.`validation_status` IN ('Validated', 'Locked')
             THEN g.`grade_point` * ei.`units_snapshot` ELSE 0 END)
    / NULLIF(
        SUM(CASE WHEN g.`grade_point` IS NOT NULL AND g.`validation_status` IN ('Validated', 'Locked')
                 THEN ei.`units_snapshot` ELSE 0 END),
        0
      ),
    4
  )                                                                      AS `cumulative_gwa`
FROM `students` s
INNER JOIN `users` u              ON u.`id` = s.`user_id`
INNER JOIN `academic_programs` ap ON ap.`id` = s.`academic_program_id`
LEFT JOIN  `enrollments` e        ON e.`student_id` = s.`id` AND e.`status` = 'Enrolled'
LEFT JOIN  `enrollment_items` ei  ON ei.`enrollment_id` = e.`id`
LEFT JOIN  `grades` g             ON g.`enrollment_item_id` = ei.`id`
GROUP BY
  s.`id`, s.`student_number`, u.`last_name`, u.`first_name`,
  ap.`program_code`, s.`classification`, s.`academic_standing`;

-- Subject Offering Availability & Schedule Summary
CREATE OR REPLACE VIEW `vw_offering_availability` AS
SELECT
  so.`id`                                      AS `subject_offering_id`,
  term.`school_year`,
  term.`semester`,
  subj.`subject_code`,
  subj.`subject_title`,
  subj.`total_units`,
  sec.`section_code`,
  CONCAT(fu.`first_name`, ' ', fu.`last_name`)  AS `instructor_name`,
  so.`max_capacity`,
  so.`enrolled_count`,
  (so.`max_capacity` - so.`enrolled_count`)     AS `available_slots`,
  so.`status`,
  GROUP_CONCAT(
    CONCAT(os.`day_of_week`, ' ', DATE_FORMAT(os.`start_time`, '%H:%i'), '-', DATE_FORMAT(os.`end_time`, '%H:%i'), ' (', r.`room_code`, ')')
    ORDER BY FIELD(os.`day_of_week`, 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'), os.`start_time`
    SEPARATOR '; '
  )                                            AS `schedule_summary`
FROM `subject_offerings` so
INNER JOIN `academic_terms` term   ON term.`id` = so.`academic_term_id`
INNER JOIN `subjects` subj         ON subj.`id` = so.`subject_id`
INNER JOIN `sections` sec          ON sec.`id` = so.`section_id`
LEFT JOIN  `faculty_profiles` fp   ON fp.`id` = so.`faculty_id`
LEFT JOIN  `users` fu              ON fu.`id` = fp.`user_id`
LEFT JOIN  `offering_schedules` os ON os.`subject_offering_id` = so.`id`
LEFT JOIN  `rooms` r               ON r.`id` = os.`room_id`
GROUP BY
  so.`id`, term.`school_year`, term.`semester`, subj.`subject_code`, subj.`subject_title`,
  subj.`total_units`, sec.`section_code`, fu.`first_name`, fu.`last_name`,
  so.`max_capacity`, so.`enrolled_count`, so.`status`;

SET FOREIGN_KEY_CHECKS = 1;
