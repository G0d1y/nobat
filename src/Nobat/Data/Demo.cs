using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Nobat.Data;

// A made-up salon, so there is something to click on right after the first start.
public static class Demo
{
    public static async Task AddAsync(NobatDb db, IPasswordHasher<Staff> hasher)
    {
        if (await db.Businesses.AnyAsync()) return;
        var salon = new Business { Slug = "demo", Name = "سالن نمونه" };
        db.Businesses.Add(salon);
        await db.SaveChangesAsync();

        Staff Person(string name, string username, Role role)
        {
            var staff = new Staff { BusinessId = salon.Id, Name = name, Username = username, Role = role };
            staff.PasswordHash = hasher.HashPassword(staff, "demo1234");
            return staff;
        }
        Staff[] team = [Person("مینا", "mina", Role.Owner), Person("نگار", "negar", Role.Staff)];
        db.Staff.AddRange(team);
        db.Services.AddRange(
            new Service { BusinessId = salon.Id, Name = "کوتاهی مو", Minutes = 45, Price = 400_000 },
            new Service { BusinessId = salon.Id, Name = "رنگ مو", Minutes = 120, Price = 1_800_000 },
            new Service { BusinessId = salon.Id, Name = "مانیکور", Minutes = 60, Price = 500_000 });
        await db.SaveChangesAsync();

        foreach (var staff in team)
            foreach (var day in Enum.GetValues<DayOfWeek>().Where(d => d != DayOfWeek.Friday))
                db.WorkingHours.AddRange(
                    new WorkingHour { StaffId = staff.Id, Day = day, Start = new(9, 0), End = new(13, 0) },
                    new WorkingHour { StaffId = staff.Id, Day = day, Start = new(15, 0), End = new(20, 0) });
        await db.SaveChangesAsync();
    }
}
