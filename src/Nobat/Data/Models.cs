namespace Nobat.Data;

public class Business
{
    public int Id { get; set; }
    public required string Slug { get; set; }
    public required string Name { get; set; }
    // A customer can cancel until this many hours before the appointment.
    public int CancelHours { get; set; } = 3;
}

public enum Role { Staff, Owner }

public class Staff
{
    public int Id { get; set; }
    public int BusinessId { get; set; }
    public required string Name { get; set; }
    public required string Username { get; set; }
    public string PasswordHash { get; set; } = "";
    public Role Role { get; set; }
}

public class Service
{
    public int Id { get; set; }
    public int BusinessId { get; set; }
    public required string Name { get; set; }
    public int Minutes { get; set; }
    public int Price { get; set; }
    public bool Active { get; set; } = true;
}

// Local time in Iran. A day can have more than one row, for example before and after lunch.
public class WorkingHour
{
    public int StaffId { get; set; }
    public DayOfWeek Day { get; set; }
    public TimeOnly Start { get; set; }
    public TimeOnly End { get; set; }
}

public enum AppointmentStatus { Booked, Cancelled, NoShow }

public class Appointment
{
    public int Id { get; set; }
    public int BusinessId { get; set; }
    public int StaffId { get; set; }
    public int ServiceId { get; set; }
    public required string CustomerName { get; set; }
    public required string Phone { get; set; }
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    // The price on the day of booking. Later price changes do not change old reports.
    public int Price { get; set; }
    public AppointmentStatus Status { get; set; }
    // Secret in the customer's link. Whoever has it can cancel.
    public required string CancelKey { get; set; }
    public DateTime? RemindAtUtc { get; set; }
}

// Every appointment holds one row per 15 minutes. The primary key (staff + start) makes a double booking impossible,
// even when two people press the button at the same moment on two servers.
public class BookedSlot
{
    public int StaffId { get; set; }
    public DateTime StartUtc { get; set; }
    public int AppointmentId { get; set; }
}

public class PhoneCode
{
    public required string Phone { get; set; }
    public required string CodeHash { get; set; }
    public DateTime SentAt { get; set; }
    public int Attempts { get; set; }
}
