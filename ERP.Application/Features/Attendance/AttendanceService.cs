using ERP.Application.Abstractions.Auditing;
using ERP.Application.Abstractions.Persistence;
using ERP.Domain.Entities;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Application.Features.Attendance;

/// <summary>One employee's attendance for a business date.</summary>
public sealed record AttendanceEntryResponse(
    long EmployeeId,
    string EmployeeCode,
    string EmployeeName,
    DateOnly WorkDate,
    string Status,
    DateTimeOffset? CheckInAt,
    DateTimeOffset? CheckOutAt,
    string? Note,
    string Source);

/// <summary>An employee leave request and its review status.</summary>
public sealed record LeaveRequestResponse(
    long Id,
    long EmployeeId,
    string EmployeeCode,
    string EmployeeName,
    long LeaveTypeId,
    string LeaveTypeName,
    DateOnly StartDate,
    DateOnly EndDate,
    bool IsHalfDay,
    string? HalfDayPart,
    string Reason,
    string Status,
    string? ReviewNote,
    DateTimeOffset CreatedAt);

/// <summary>An employee permission-time request and its review status.</summary>
public sealed record PermissionRequestResponse(
    long Id,
    long EmployeeId,
    string EmployeeCode,
    string EmployeeName,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string Reason,
    string Status,
    string? ReviewNote,
    DateTimeOffset CreatedAt);

/// <summary>Attendance timezone and scheduled workdays.</summary>
public sealed record AttendanceSettingsResponse(string TimeZoneId, IReadOnlyList<string> WorkingDays);
/// <summary>Requested business timezone and scheduled workdays.</summary>
public sealed record AttendanceSettingsRequest(string TimeZoneId, IReadOnlyList<string> WorkingDays);
/// <summary>Manual attendance values for one employee and date.</summary>
public sealed record ManualAttendanceRequest(
    long EmployeeId,
    DateOnly WorkDate,
    string Status,
    DateTimeOffset? CheckInAt,
    DateTimeOffset? CheckOutAt,
    string? Note);
/// <summary>Full-day or half-day leave request values.</summary>
public sealed record LeaveApplicationRequest(
    long LeaveTypeId,
    DateOnly StartDate,
    DateOnly EndDate,
    bool IsHalfDay,
    string? HalfDayPart,
    string Reason);
/// <summary>Start, end, and reason for permission time away.</summary>
public sealed record PermissionApplicationRequest(
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string Reason);
/// <summary>Approval or rejection information for a request.</summary>
public sealed record RequestDecision(string Decision, string? Note);

public sealed class EmployeeNotLinkedException()
    : Exception("Link this login to an active employee record before using employee self-service.");

public interface IAttendanceService
{
    Task<IReadOnlyList<AttendanceEntryResponse>> GetAttendanceAsync(DateOnly date, CancellationToken cancellationToken);
    Task<AttendanceEntryResponse> GetMyTodayAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<AttendanceEntryResponse>> GetMyAttendanceAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);
    Task<AttendanceEntryResponse> CheckInAsync(CancellationToken cancellationToken);
    Task<AttendanceEntryResponse> CheckOutAsync(CancellationToken cancellationToken);
    Task<AttendanceEntryResponse> MarkAttendanceAsync(ManualAttendanceRequest request, CancellationToken cancellationToken);
    Task<AttendanceSettingsResponse> GetSettingsAsync(CancellationToken cancellationToken);
    Task<AttendanceSettingsResponse> UpdateSettingsAsync(AttendanceSettingsRequest request, CancellationToken cancellationToken);
    Task<IReadOnlyList<LeaveRequestResponse>> GetLeaveRequestsAsync(bool mine, CancellationToken cancellationToken);
    Task<LeaveRequestResponse> ApplyLeaveAsync(LeaveApplicationRequest request, CancellationToken cancellationToken);
    Task<LeaveRequestResponse?> DecideLeaveAsync(long id, RequestDecision decision, CancellationToken cancellationToken);
    Task<bool> CancelLeaveAsync(long id, CancellationToken cancellationToken);
    Task<IReadOnlyList<PermissionRequestResponse>> GetPermissionRequestsAsync(bool mine, CancellationToken cancellationToken);
    Task<PermissionRequestResponse> ApplyPermissionAsync(PermissionApplicationRequest request, CancellationToken cancellationToken);
    Task<PermissionRequestResponse?> DecidePermissionAsync(long id, RequestDecision decision, CancellationToken cancellationToken);
    Task<bool> CancelPermissionAsync(long id, CancellationToken cancellationToken);
}

public sealed class AttendanceService(
    IUnitOfWork unitOfWork,
    ICurrentUserService currentUser) : IAttendanceService
{
    private static readonly string[] DefaultWorkingDays =
        ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];

    public async Task<IReadOnlyList<AttendanceEntryResponse>> GetAttendanceAsync(
        DateOnly date,
        CancellationToken cancellationToken)
    {
        var employees = await unitOfWork.Repository<Employee>().Query()
            .Where(item => item.IsActive)
            .OrderBy(item => item.Name)
            .Select(item => new { item.Id, item.EmployeeCode, item.Name })
            .ToListAsync(cancellationToken);
        var attendance = await unitOfWork.Repository<AttendanceRecord>().Query()
            .Where(item => item.WorkDate == date)
            .ToDictionaryAsync(item => item.EmployeeId, cancellationToken);
        var leaves = await unitOfWork.Repository<LeaveRequest>().Query()
            .Where(item => item.Status == "Approved" && item.StartDate <= date && item.EndDate >= date)
            .Select(item => new { item.EmployeeId, item.IsHalfDay })
            .ToListAsync(cancellationToken);
        var leaveByEmployee = leaves.GroupBy(item => item.EmployeeId)
            .ToDictionary(group => group.Key, group => group.Any(item => !item.IsHalfDay) ? "Leave" : "Half-day leave");

        return employees.Select(employee =>
        {
            attendance.TryGetValue(employee.Id, out var record);
            return new AttendanceEntryResponse(
                employee.Id,
                employee.EmployeeCode,
                employee.Name,
                date,
                record?.Status ?? leaveByEmployee.GetValueOrDefault(employee.Id) ?? "Not marked",
                record?.CheckInAt,
                record?.CheckOutAt,
                record?.Note,
                record?.Source ?? "None");
        }).ToArray();
    }

    public async Task<IReadOnlyList<AttendanceEntryResponse>> GetMyAttendanceAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken)
    {
        if (to < from)
            throw new ValidationException("The end date must be on or after the start date.");
        var employee = await GetLinkedEmployeeAsync(cancellationToken);
        return await unitOfWork.Repository<AttendanceRecord>().Query()
            .Where(item => item.EmployeeId == employee.Id && item.WorkDate >= from && item.WorkDate <= to)
            .OrderByDescending(item => item.WorkDate)
            .Select(item => new AttendanceEntryResponse(
                employee.Id, employee.EmployeeCode, employee.Name, item.WorkDate, item.Status,
                item.CheckInAt, item.CheckOutAt, item.Note, item.Source))
            .ToListAsync(cancellationToken);
    }

    public async Task<AttendanceEntryResponse> GetMyTodayAsync(CancellationToken cancellationToken)
    {
        var employee = await GetLinkedEmployeeAsync(cancellationToken);
        var settings = await GetSettingsAsync(cancellationToken);
        var workDate = BusinessDate(settings.TimeZoneId, DateTimeOffset.UtcNow);
        var record = await unitOfWork.Repository<AttendanceRecord>().Query()
            .FirstOrDefaultAsync(item => item.EmployeeId == employee.Id && item.WorkDate == workDate, cancellationToken);
        var leave = await unitOfWork.Repository<LeaveRequest>().Query()
            .Where(item => item.EmployeeId == employee.Id && item.Status == "Approved"
                && item.StartDate <= workDate && item.EndDate >= workDate)
            .Select(item => new { item.IsHalfDay })
            .FirstOrDefaultAsync(cancellationToken);
        var status = record?.Status ?? (leave is null ? "Not marked" : leave.IsHalfDay ? "Half-day leave" : "Leave");
        return new AttendanceEntryResponse(employee.Id, employee.EmployeeCode, employee.Name, workDate,
            status, record?.CheckInAt, record?.CheckOutAt, record?.Note, record?.Source ?? "None");
    }

    public async Task<AttendanceEntryResponse> CheckInAsync(CancellationToken cancellationToken)
    {
        var employee = await GetLinkedEmployeeAsync(cancellationToken);
        var settings = await GetSettingsAsync(cancellationToken);
        var workDate = BusinessDate(settings.TimeZoneId, DateTimeOffset.UtcNow);
        if (!settings.WorkingDays.Contains(workDate.DayOfWeek.ToString(), StringComparer.OrdinalIgnoreCase))
            throw new ValidationException("Today is not configured as a working day.");
        var repository = unitOfWork.Repository<AttendanceRecord>();
        var record = await repository.Query(asNoTracking: false)
            .FirstOrDefaultAsync(item => item.EmployeeId == employee.Id && item.WorkDate == workDate, cancellationToken);
        if (record?.CheckInAt is not null)
            throw new ValidationException("Attendance has already been checked in for today.");
        if (record is null)
        {
            record = new AttendanceRecord
            {
                EmployeeId = employee.Id,
                WorkDate = workDate,
                Status = "Present",
                Source = "Self"
            };
            await repository.AddAsync(record, cancellationToken);
        }
        record.Status = "Present";
        record.CheckInAt = DateTimeOffset.UtcNow;
        record.Source = "Self";
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new AttendanceEntryResponse(employee.Id, employee.EmployeeCode, employee.Name, workDate,
            record.Status, record.CheckInAt, record.CheckOutAt, record.Note, record.Source);
    }

    public async Task<AttendanceEntryResponse> CheckOutAsync(CancellationToken cancellationToken)
    {
        var employee = await GetLinkedEmployeeAsync(cancellationToken);
        var settings = await GetSettingsAsync(cancellationToken);
        var workDate = BusinessDate(settings.TimeZoneId, DateTimeOffset.UtcNow);
        var record = await unitOfWork.Repository<AttendanceRecord>().Query(asNoTracking: false)
            .FirstOrDefaultAsync(item => item.EmployeeId == employee.Id && item.WorkDate == workDate, cancellationToken);
        if (record?.CheckInAt is null)
            throw new ValidationException("Check in before checking out.");
        if (record.CheckOutAt is not null)
            throw new ValidationException("Attendance has already been checked out for today.");
        record.CheckOutAt = DateTimeOffset.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new AttendanceEntryResponse(employee.Id, employee.EmployeeCode, employee.Name, workDate,
            record.Status, record.CheckInAt, record.CheckOutAt, record.Note, record.Source);
    }

    public async Task<AttendanceEntryResponse> MarkAttendanceAsync(
        ManualAttendanceRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Status))
            throw new ValidationException("Select an attendance status.");
        var status = request.Status.Trim();
        if (status is not ("Present" or "Absent" or "Leave" or "Half day"))
            throw new ValidationException("Status must be Present, Absent, Leave, or Half day.");
        if (request.CheckOutAt is not null && request.CheckInAt is null)
            throw new ValidationException("A check-in time is required when a check-out time is recorded.");
        if (request.CheckInAt is not null && request.CheckOutAt < request.CheckInAt)
            throw new ValidationException("Check-out time must be after check-in time.");
        if (request.Note is { Length: > 1000 })
            throw new ValidationException("Attendance notes must be 1000 characters or fewer.");
        if (status != "Present" && (request.CheckInAt is not null || request.CheckOutAt is not null))
            throw new ValidationException("Check-in and check-out times can only be recorded for present employees.");

        var employee = await unitOfWork.Repository<Employee>().Query()
            .FirstOrDefaultAsync(item => item.Id == request.EmployeeId, cancellationToken)
            ?? throw new ValidationException("The selected employee does not exist.");
        var repository = unitOfWork.Repository<AttendanceRecord>();
        var record = await repository.Query(asNoTracking: false)
            .FirstOrDefaultAsync(item => item.EmployeeId == employee.Id && item.WorkDate == request.WorkDate, cancellationToken);
        if (record is null)
        {
            record = new AttendanceRecord { EmployeeId = employee.Id, WorkDate = request.WorkDate };
            await repository.AddAsync(record, cancellationToken);
        }
        record.Status = status;
        record.CheckInAt = request.CheckInAt;
        record.CheckOutAt = request.CheckOutAt;
        record.Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        record.Source = "Manual";
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new AttendanceEntryResponse(employee.Id, employee.EmployeeCode, employee.Name, request.WorkDate,
            record.Status, record.CheckInAt, record.CheckOutAt, record.Note, record.Source);
    }

    public async Task<AttendanceSettingsResponse> GetSettingsAsync(CancellationToken cancellationToken)
    {
        var settings = await unitOfWork.Repository<AttendanceSettings>().Query()
            .FirstOrDefaultAsync(item => item.Id == 1, cancellationToken);
        return settings is null
            ? new AttendanceSettingsResponse("Asia/Kolkata", DefaultWorkingDays)
            : new AttendanceSettingsResponse(settings.TimeZoneId, ParseWorkingDays(settings.WorkingDays));
    }

    public async Task<AttendanceSettingsResponse> UpdateSettingsAsync(
        AttendanceSettingsRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.TimeZoneId) || request.WorkingDays is null)
            throw new ValidationException("A timezone and at least one working day are required.");
        if (request.WorkingDays.Count == 0 || request.WorkingDays.Any(string.IsNullOrWhiteSpace))
            throw new ValidationException("Select at least one valid working day.");
        var timeZoneId = request.TimeZoneId.Trim();
        try
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            throw new ValidationException("Select a valid business time zone.");
        }
        catch (InvalidTimeZoneException)
        {
            throw new ValidationException("Select a valid business time zone.");
        }

        var days = new List<string>(request.WorkingDays.Count);
        foreach (var value in request.WorkingDays)
        {
            if (!Enum.TryParse<DayOfWeek>(value, true, out var day))
                throw new ValidationException("Select only valid working days.");
            days.Add(day.ToString());
        }
        var uniqueDays = days.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var repository = unitOfWork.Repository<AttendanceSettings>();
        var settings = await repository.Query(asNoTracking: false).FirstOrDefaultAsync(item => item.Id == 1, cancellationToken);
        if (settings is null)
        {
            settings = new AttendanceSettings { Id = 1 };
            await repository.AddAsync(settings, cancellationToken);
        }
        settings.TimeZoneId = timeZoneId;
        settings.WorkingDays = string.Join(',', uniqueDays);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new AttendanceSettingsResponse(settings.TimeZoneId, uniqueDays);
    }

    public async Task<IReadOnlyList<LeaveRequestResponse>> GetLeaveRequestsAsync(
        bool mine,
        CancellationToken cancellationToken)
    {
        var query =
            from request in unitOfWork.Repository<LeaveRequest>().Query()
            join employee in unitOfWork.Repository<Employee>().Query() on request.EmployeeId equals employee.Id
            join leaveType in unitOfWork.Repository<LeaveType>().Query() on request.LeaveTypeId equals leaveType.Id
            select new { request, employee.EmployeeCode, EmployeeName = employee.Name, LeaveTypeName = leaveType.Name };
        if (mine)
        {
            var employee = await GetLinkedEmployeeAsync(cancellationToken);
            query = query.Where(item => item.request.EmployeeId == employee.Id);
        }
        var rows = await query.OrderByDescending(item => item.request.CreatedAt).ToListAsync(cancellationToken);
        return rows.Select(item => ToResponse(item.request, item.EmployeeCode, item.EmployeeName, item.LeaveTypeName)).ToArray();
    }

    public async Task<LeaveRequestResponse> ApplyLeaveAsync(
        LeaveApplicationRequest request,
        CancellationToken cancellationToken)
    {
        if (request.EndDate < request.StartDate)
            throw new ValidationException("The end date must be on or after the start date.");
        if (request.IsHalfDay && request.StartDate != request.EndDate)
            throw new ValidationException("A half-day leave must be for one day.");
        if (request.IsHalfDay && request.HalfDayPart is not ("Morning" or "Afternoon"))
            throw new ValidationException("Select Morning or Afternoon for a half-day leave.");
        if (!request.IsHalfDay && !string.IsNullOrWhiteSpace(request.HalfDayPart))
            throw new ValidationException("Half-day part is only valid for a half-day leave.");
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Length > 1000)
            throw new ValidationException("Enter a leave reason of 1 to 1000 characters.");
        if (request.HalfDayPart is { Length: > 16 })
            throw new ValidationException("Leave details exceed their allowed length.");

        var employee = await GetLinkedEmployeeAsync(cancellationToken);
        var leaveType = await unitOfWork.Repository<LeaveType>().Query()
            .FirstOrDefaultAsync(item => item.Id == request.LeaveTypeId && item.IsActive, cancellationToken)
            ?? throw new ValidationException("Select an active leave type.");
        var overlaps = await unitOfWork.Repository<LeaveRequest>().Query()
            .AnyAsync(item => item.EmployeeId == employee.Id
                && (item.Status == "Pending" || item.Status == "Approved")
                && item.StartDate <= request.EndDate
                && item.EndDate >= request.StartDate
                && !(item.IsHalfDay && request.IsHalfDay
                    && item.StartDate == request.StartDate
                    && item.EndDate == request.EndDate
                    && item.HalfDayPart != request.HalfDayPart), cancellationToken);
        if (overlaps)
            throw new ValidationException("A pending or approved leave already overlaps these dates.");
        var entity = new LeaveRequest
        {
            EmployeeId = employee.Id,
            LeaveTypeId = leaveType.Id,
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            IsHalfDay = request.IsHalfDay,
            HalfDayPart = request.IsHalfDay ? request.HalfDayPart : null,
            Reason = request.Reason.Trim()
        };
        await unitOfWork.Repository<LeaveRequest>().AddAsync(entity, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ToResponse(entity, employee.EmployeeCode, employee.Name, leaveType.Name);
    }

    public async Task<LeaveRequestResponse?> DecideLeaveAsync(
        long id,
        RequestDecision decision,
        CancellationToken cancellationToken)
    {
        var status = ReadDecision(decision.Decision);
        var repository = unitOfWork.Repository<LeaveRequest>();
        var request = await repository.Query(asNoTracking: false).FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (request is null) return null;
        if (request.Status != "Pending")
            throw new ValidationException("Only pending leave requests can be reviewed.");
        if (decision.Note is { Length: > 1000 })
            throw new ValidationException("Review notes must be 1000 characters or fewer.");
        if (status == "Approved" && await repository.Query().AnyAsync(item => item.Id != id
                && item.EmployeeId == request.EmployeeId && item.Status == "Approved"
                && item.StartDate <= request.EndDate && item.EndDate >= request.StartDate
                && !(item.IsHalfDay && request.IsHalfDay
                    && item.StartDate == request.StartDate
                    && item.EndDate == request.EndDate
                    && item.HalfDayPart != request.HalfDayPart), cancellationToken))
            throw new ValidationException("An approved leave already overlaps these dates.");
        request.Status = status;
        request.ReviewedBy = currentUser.UserId;
        request.ReviewedAt = DateTimeOffset.UtcNow;
        request.ReviewNote = string.IsNullOrWhiteSpace(decision.Note) ? null : decision.Note.Trim();
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var row = await unitOfWork.Repository<LeaveRequest>().Query()
            .Where(item => item.Id == id)
            .Join(unitOfWork.Repository<Employee>().Query(), item => item.EmployeeId, employee => employee.Id,
                (item, employee) => new { item, employee.EmployeeCode, EmployeeName = employee.Name })
            .Join(unitOfWork.Repository<LeaveType>().Query(), item => item.item.LeaveTypeId, type => type.Id,
                (item, type) => new { item.item, item.EmployeeCode, item.EmployeeName, LeaveTypeName = type.Name })
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : ToResponse(row.item, row.EmployeeCode, row.EmployeeName, row.LeaveTypeName);
    }

    public async Task<bool> CancelLeaveAsync(long id, CancellationToken cancellationToken)
    {
        var employee = await GetLinkedEmployeeAsync(cancellationToken);
        var request = await unitOfWork.Repository<LeaveRequest>().Query(asNoTracking: false)
            .FirstOrDefaultAsync(item => item.Id == id && item.EmployeeId == employee.Id, cancellationToken);
        if (request is null) return false;
        if (request.Status != "Pending")
            throw new ValidationException("Only pending leave requests can be cancelled.");
        request.Status = "Cancelled";
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<PermissionRequestResponse>> GetPermissionRequestsAsync(
        bool mine,
        CancellationToken cancellationToken)
    {
        var query = from request in unitOfWork.Repository<PermissionRequest>().Query()
                    join employee in unitOfWork.Repository<Employee>().Query() on request.EmployeeId equals employee.Id
                    select new { request, employee.EmployeeCode, EmployeeName = employee.Name };
        if (mine)
        {
            var employee = await GetLinkedEmployeeAsync(cancellationToken);
            query = query.Where(item => item.request.EmployeeId == employee.Id);
        }
        var rows = await query.OrderByDescending(item => item.request.CreatedAt).ToListAsync(cancellationToken);
        return rows.Select(item => ToResponse(item.request, item.EmployeeCode, item.EmployeeName)).ToArray();
    }

    public async Task<PermissionRequestResponse> ApplyPermissionAsync(
        PermissionApplicationRequest request,
        CancellationToken cancellationToken)
    {
        if (request.EndsAt <= request.StartsAt)
            throw new ValidationException("Permission end time must be after its start time.");
        var settings = await GetSettingsAsync(cancellationToken);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(settings.TimeZoneId);
        if (TimeZoneInfo.ConvertTime(request.StartsAt, zone).Date != TimeZoneInfo.ConvertTime(request.EndsAt, zone).Date)
            throw new ValidationException("A permission request must start and end on the same calendar date.");
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Length > 1000)
            throw new ValidationException("Enter a permission reason of 1 to 1000 characters.");
        var employee = await GetLinkedEmployeeAsync(cancellationToken);
        var overlaps = await unitOfWork.Repository<PermissionRequest>().Query()
            .AnyAsync(item => item.EmployeeId == employee.Id
                && (item.Status == "Pending" || item.Status == "Approved")
                && item.StartsAt < request.EndsAt && item.EndsAt > request.StartsAt, cancellationToken);
        if (overlaps)
            throw new ValidationException("A pending or approved permission request overlaps this time.");
        var entity = new PermissionRequest
        {
            EmployeeId = employee.Id,
            StartsAt = request.StartsAt,
            EndsAt = request.EndsAt,
            Reason = request.Reason.Trim()
        };
        await unitOfWork.Repository<PermissionRequest>().AddAsync(entity, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ToResponse(entity, employee.EmployeeCode, employee.Name);
    }

    public async Task<PermissionRequestResponse?> DecidePermissionAsync(
        long id,
        RequestDecision decision,
        CancellationToken cancellationToken)
    {
        var repository = unitOfWork.Repository<PermissionRequest>();
        var request = await repository.Query(asNoTracking: false).FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (request is null) return null;
        if (request.Status != "Pending")
            throw new ValidationException("Only pending permission requests can be reviewed.");
        if (decision.Note is { Length: > 1000 })
            throw new ValidationException("Review notes must be 1000 characters or fewer.");
        request.Status = ReadDecision(decision.Decision);
        request.ReviewedBy = currentUser.UserId;
        request.ReviewedAt = DateTimeOffset.UtcNow;
        request.ReviewNote = string.IsNullOrWhiteSpace(decision.Note) ? null : decision.Note.Trim();
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var row = await unitOfWork.Repository<PermissionRequest>().Query()
            .Where(item => item.Id == id)
            .Join(unitOfWork.Repository<Employee>().Query(), item => item.EmployeeId, employee => employee.Id,
                (item, employee) => new { item, employee.EmployeeCode, EmployeeName = employee.Name })
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : ToResponse(row.item, row.EmployeeCode, row.EmployeeName);
    }

    public async Task<bool> CancelPermissionAsync(long id, CancellationToken cancellationToken)
    {
        var employee = await GetLinkedEmployeeAsync(cancellationToken);
        var request = await unitOfWork.Repository<PermissionRequest>().Query(asNoTracking: false)
            .FirstOrDefaultAsync(item => item.Id == id && item.EmployeeId == employee.Id, cancellationToken);
        if (request is null) return false;
        if (request.Status != "Pending")
            throw new ValidationException("Only pending permission requests can be cancelled.");
        request.Status = "Cancelled";
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }

    private async Task<Employee> GetLinkedEmployeeAsync(CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new EmployeeNotLinkedException();
        return await unitOfWork.Repository<Employee>().Query()
            .FirstOrDefaultAsync(item => item.UserId == userId && item.IsActive, cancellationToken)
            ?? throw new EmployeeNotLinkedException();
    }

    private static DateOnly BusinessDate(string timeZoneId, DateTimeOffset now)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
    }

    private static string[] ParseWorkingDays(string value) =>
        value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string ReadDecision(string decision) => decision.Trim().ToLowerInvariant() switch
    {
        "approve" or "approved" => "Approved",
        "reject" or "rejected" => "Rejected",
        _ => throw new ValidationException("Decision must be Approve or Reject.")
    };

    private static LeaveRequestResponse ToResponse(LeaveRequest request, string code, string name, string leaveTypeName) =>
        new(request.Id, request.EmployeeId, code, name, request.LeaveTypeId, leaveTypeName,
            request.StartDate, request.EndDate, request.IsHalfDay, request.HalfDayPart,
            request.Reason, request.Status, request.ReviewNote, request.CreatedAt);

    private static PermissionRequestResponse ToResponse(PermissionRequest request, string code, string name) =>
        new(request.Id, request.EmployeeId, code, name, request.StartsAt, request.EndsAt,
            request.Reason, request.Status, request.ReviewNote, request.CreatedAt);
}
