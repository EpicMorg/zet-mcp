using System.Runtime.InteropServices;

namespace FakeZet;

internal static class Program
{
    [DllImport("user32")] private static extern nint CreateMenu();
    [DllImport("user32")] private static extern nint CreatePopupMenu();
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern bool AppendMenuW(nint menu, uint flags, nint item, string text);
    [DllImport("user32")] private static extern bool SetMenu(nint window, nint menu);

    [STAThread]
    private static void Main()
    {
        var form = new Form { Text = "ZET Иван Тестов", ClientSize = new Size(400, 200), StartPosition = FormStartPosition.Manual, Location = new Point(700, 20) };
        form.Controls.Add(new TextBox { Text = "Иван Тестов", Location = new Point(10, 10), Width = 200 });
        form.Controls.Add(new TextBox { Text = "7.02.1990", Location = new Point(10, 40), Width = 100 });
        form.HandleCreated += (_, _) =>
        {
            nint bar = CreateMenu(), popup = CreatePopupMenu();
            AppendMenuW(popup, 0, 101, "Интерпретация");
            AppendMenuW(popup, 0, 102, "Тайное имя");
            AppendMenuW(bar, 0x10, popup, "Гороскоп");
            SetMenu(form.Handle, bar);
        };
        Application.Run(form);
    }
}
