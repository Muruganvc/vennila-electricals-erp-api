-- Permanently remove workforce, leave, permission-time, and attendance data.
-- Keep the cleanup atomic so a failure does not leave a partially removed feature.
BEGIN;

-- Resolve unqualified table names against the application's schema.
SET LOCAL search_path TO public;

-- Remove role assignments before deleting their referenced permission rows.
DELETE FROM role_permissions
WHERE permission_id IN (
    SELECT id
    FROM permissions
    WHERE permission_key IN (
        'employees.read', 'employees.create', 'employees.update', 'employees.delete',
        'leave-types.read', 'leave-types.create', 'leave-types.update', 'leave-types.delete',
        'leave.read', 'leave.apply', 'leave.approve',
        'permission-time.read', 'permission-time.apply', 'permission-time.approve',
        'attendance.read', 'attendance.mark', 'attendance.self', 'attendance.settings'
    )
);

-- Delete all Workforce-related permissions from the catalogue.
DELETE FROM permissions
WHERE permission_key IN (
    'employees.read', 'employees.create', 'employees.update', 'employees.delete',
    'leave-types.read', 'leave-types.create', 'leave-types.update', 'leave-types.delete',
    'leave.read', 'leave.apply', 'leave.approve',
    'permission-time.read', 'permission-time.apply', 'permission-time.approve',
    'attendance.read', 'attendance.mark', 'attendance.self', 'attendance.settings'
);

-- Remove audit details that may contain Workforce personal data.
DELETE FROM audit_logs
WHERE entity_type IN ('Employee', 'LeaveType', 'LeaveRequest', 'PermissionRequest');

-- Drop request tables before the employee and leave-type tables they reference.
DROP TABLE IF EXISTS leave_requests;
DROP TABLE IF EXISTS permission_requests;
DROP TABLE IF EXISTS attendance_records;

-- Drop Workforce parent/configuration tables after their dependent tables.
DROP TABLE IF EXISTS leave_types;
DROP TABLE IF EXISTS employees;
DROP TABLE IF EXISTS attendance_settings;

-- Commit the permission, audit, and schema cleanup together.
COMMIT;
