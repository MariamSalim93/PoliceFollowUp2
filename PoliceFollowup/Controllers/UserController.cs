using SharedLayer.UserModels;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;
using System.Web.Mvc;

namespace PoliceFollowup.Controllers
{
    public class UserController : Controller
    {
        private const int SYSTEM_ID = 5;

        [HttpGet]
        public ActionResult Login()
        {
            return View();
        }

        // Brute-force protection (security scan: weak password policy / no lockout).
        // Counted from the shared login_logs table, so the SystemPermissions database needs no change.
        private static int MaxFailedAttempts => AppSettingInt("LoginMaxFailedAttempts", 5);
        private static int LockoutMinutes => AppSettingInt("LoginLockoutMinutes", 15);
        private static int MaxFailedAttemptsPerIp => AppSettingInt("LoginMaxFailedAttemptsPerIp", 20);

        private const string LockedOutMessage = "تم إيقاف الدخول مؤقتاً بسبب تكرار المحاولات الخاطئة، يرجى المحاولة بعد {0} دقيقة";
        private const string WrongCredentialsMessage = "اسم المستخدم أو رمز المرور غير صحيح الرجاء المحاولة مرة أخرى";

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Login(User model)
        {
            using (var context = new UserContext())
            {
                // the connection's own address: X-Forwarded-For can be forged, so it is not used for the lockout
                string userIpAddress = Request.UserHostAddress;
                DateTime windowStart = DateTime.Now.AddMinutes(-LockoutMinutes);

                // too many attempts with unknown user names from this address (guessing user names) → refuse.
                // Only unknown names count, so users behind one shared proxy address are not locked out together.
                int ipFailures = context.LoginLogs.Count(l => l.SystemId == SYSTEM_ID && l.Success == false && l.UserId == null
                                                            && l.IpAddress == userIpAddress && l.LoginTime >= windowStart);
                if (ipFailures >= MaxFailedAttemptsPerIp)
                {
                    ViewBag.error = string.Format(LockedOutMessage, LockoutMinutes);
                    ModelState.Clear();
                    return View(model);
                }

                string userName = (model.UserName ?? "").Trim();
                var account = context.Users.FirstOrDefault(u => u.UserName == userName);

                // too many failed attempts on this account since its last successful login → refuse,
                // even with the right password, until the lockout time has passed
                if (account != null && IsLockedOut(context, account.UserId, windowStart))
                {
                    ViewBag.error = string.Format(LockedOutMessage, LockoutMinutes);
                    ModelState.Clear();
                    return View(model);
                }

                // password compared in C# (exact, case-sensitive); in SQL the column collation ignores case.
                // An inactive account is treated like a wrong password.
                var user = account != null && account.IsActive != false && PasswordMatches(account.PasswordHash, model.PasswordHash)
                    ? account
                    : null;

                // failed attempts are logged against the account, so they count towards its lockout
                int? userId = account?.UserId;

                if (user != null)
                {
                    var userPermission = (from up in context.UsersPermissions
                                          join r in context.Roles on up.RoleId equals r.RoleId
                                          where up.UserId == user.UserId && up.SystemId == SYSTEM_ID
                                          select new
                                          {
                                              up.SystemId,
                                              Role = r.RoleId,
                                              Name = r.RoleName
                                          }).FirstOrDefault();

                    if (userPermission != null)
                    {
                        // Set session variables
                        Session["UserName"] = user.UserName;
                        Session["EmployeeName"] = user.EmployeeName;
                        Session["UserId"] = user.UserId;
                        Session["RoleId"] = userPermission.Role;
                        Session["RoleName"] = userPermission.Name;
                        Session["Department"] = user.Department;
                        Session["Section"] = user.Section;
                        Session["Branch"] = user.Branch;
                        Session["SystemId"] = SYSTEM_ID;

                        // Log successful login (once; it also ends the account's failed-attempt count)
                        context.LoginLogs.Add(new LoginLog
                        {
                            UserId = user.UserId,
                            SystemId = SYSTEM_ID,
                            LoginTime = DateTime.Now,
                            IpAddress = userIpAddress,
                            Success = true
                        });
                        context.SaveChanges();

                        return RedirectToAction("Index", "Home");
                    }
                    else
                    {
                        // User exists but no permission for system
                        ViewBag.error = "لا تملك صلاحية الدخول إلى هذا النظام. يرجى تقدم طلب صلاحية";
                        ModelState.Clear();
                    }
                }
                else
                {
                    ViewBag.error = WrongCredentialsMessage;
                    ModelState.Clear();
                }

                // Log failed login attempt
                context.LoginLogs.Add(new LoginLog
                {
                    UserId = userId, // Can be null if user not found
                    SystemId = SYSTEM_ID,
                    LoginTime = DateTime.Now,
                    IpAddress = userIpAddress,
                    Success = false
                });
                context.SaveChanges();

                return View(model);
            }
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult LogOff()
        {
            Session.Clear();
            Session.Abandon();   // end the session on the server too, not just empty it
            return RedirectToAction("Login", "User");
        }

        // Locked when the account has MaxFailedAttempts failures in this system within the lockout window
        // and no successful login after them.
        private static bool IsLockedOut(UserContext context, int userId, DateTime windowStart)
        {
            DateTime? lastSuccess = context.LoginLogs
                .Where(l => l.UserId == userId && l.SystemId == SYSTEM_ID && l.Success == true)
                .Max(l => l.LoginTime);

            DateTime from = lastSuccess.HasValue && lastSuccess.Value > windowStart ? lastSuccess.Value : windowStart;

            int failures = context.LoginLogs.Count(l => l.UserId == userId && l.SystemId == SYSTEM_ID
                                                     && l.Success == false && l.LoginTime > from);
            return failures >= MaxFailedAttempts;
        }

        // exact, case-sensitive comparison that takes the same time wherever the first difference is
        private static bool PasswordMatches(string stored, string entered)
        {
            if (stored == null || entered == null) return false;
            byte[] a = System.Text.Encoding.UTF8.GetBytes(stored);
            byte[] b = System.Text.Encoding.UTF8.GetBytes(entered);
            int diff = a.Length ^ b.Length;
            for (int i = 0; i < Math.Min(a.Length, b.Length); i++)
                diff |= a[i] ^ b[i];
            return diff == 0;
        }

        private static int AppSettingInt(string key, int fallback)
        {
            int value;
            return int.TryParse(System.Configuration.ConfigurationManager.AppSettings[key], out value) && value > 0 ? value : fallback;
        }
    }
}
