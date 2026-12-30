BEGIN;

DELETE FROM role_permissions
WHERE permission_id IN (
    SELECT id
    FROM permissions
    WHERE permission_key LIKE 'attendance.%'
);

DELETE FROM permissions
WHERE permission_key LIKE 'attendance.%';

DROP TABLE IF EXISTS attendance_records;
DROP TABLE IF EXISTS attendance_settings;

COMMIT;
