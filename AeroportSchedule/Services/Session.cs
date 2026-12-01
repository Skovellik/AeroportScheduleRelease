namespace AeroportSchedule.Services
{
    /// <summary>
    /// Текущий пользователь и его роль. Заполняется один раз после успешного
    /// входа (AuthService.Login) и читается всеми окнами приложения.
    /// </summary>
    public static class Session
    {
        public static int UserID { get; private set; }
        public static string Login { get; private set; } = "";
        public static string FullName { get; private set; } = "";
        public static string RoleCode { get; private set; } = "";
        public static string RoleName { get; private set; } = "";

        public static bool IsWorker => RoleCode == "Worker";
        public static bool IsAdmin  => RoleCode == "Admin";
        public static bool IsCeo    => RoleCode == "CEO";

        /// <summary>Изменение данных разрешено работнику и администратору (CEO — только просмотр).</summary>
        public static bool CanEdit => IsWorker || IsAdmin;

        /// <summary>Модерация заявок доступна только администратору.</summary>
        public static bool CanModerate => IsAdmin;

        /// <summary>Журнал изменений видят администратор и CEO.</summary>
        public static bool CanSeeJournal => IsAdmin || IsCeo;

        public static void Start(int userId, string login, string fullName, string roleCode, string roleName)
        {
            UserID = userId;
            Login = login ?? "";
            FullName = fullName ?? "";
            RoleCode = roleCode ?? "";
            RoleName = roleName ?? "";
        }
    }
}
