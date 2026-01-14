using Npgsql;
using System;
using System.Data;
using System.Windows.Forms;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;

namespace LibraryApp
{
    public class Form1 : Form
    {
        // ========== ДОБАВЛЕННЫЕ КЛАССЫ ДЛЯ УПРАВЛЕНИЯ ДОСТУПОМ ==========

        // Перечисление ролей пользователей
        public enum UserRole
        {
            Reader,      // Читатель
            Librarian,   // Работник библиотеки
            Head         // Заведующий
        }

        // Перечисление таблиц
        public enum TableType
        {
            Books,               // Книги
            Readers,             // Читатель
            BookCopies,          // Экземпляры книги
            LibraryEmployees,    // Работник библиотеки
            BookIssues,          // Выдача/возврат книги
            AllTables           // Все таблицы
        }

        // Перечисление операций
        public enum Operation
        {
            Select,
            Insert,
            Update,
            Delete
        }

        // Класс для управления правами доступа
        public class AccessManager
        {
            // Матрица доступа на основе вашей таблицы
            private static Dictionary<(TableType, UserRole), HashSet<Operation>> _accessMatrix =
                new Dictionary<(TableType, UserRole), HashSet<Operation>>
            {
                // Таблица "Книги"
                { (TableType.Books, UserRole.Reader), new HashSet<Operation> { Operation.Select } },
                { (TableType.Books, UserRole.Librarian), new HashSet<Operation> { Operation.Select, Operation.Insert, Operation.Update } },
                { (TableType.Books, UserRole.Head), new HashSet<Operation> { Operation.Select, Operation.Insert, Operation.Update, Operation.Delete } },

                // Таблица "Читатель"
                { (TableType.Readers, UserRole.Reader), new HashSet<Operation> { Operation.Select } }, // Только свои записи
                { (TableType.Readers, UserRole.Librarian), new HashSet<Operation> { Operation.Select, Operation.Insert, Operation.Update } },
                { (TableType.Readers, UserRole.Head), new HashSet<Operation> { Operation.Select, Operation.Insert, Operation.Update, Operation.Delete } },

                // Таблица "Экземпляры книги"
                { (TableType.BookCopies, UserRole.Reader), new HashSet<Operation> { Operation.Select } },
                { (TableType.BookCopies, UserRole.Librarian), new HashSet<Operation> { Operation.Select, Operation.Insert, Operation.Update } },
                { (TableType.BookCopies, UserRole.Head), new HashSet<Operation> { Operation.Select, Operation.Insert, Operation.Update, Operation.Delete } },

                // Таблица "Работник библиотеки"
                { (TableType.LibraryEmployees, UserRole.Reader), new HashSet<Operation> { } }, // Нет доступа
                { (TableType.LibraryEmployees, UserRole.Librarian), new HashSet<Operation> { Operation.Select } },
                { (TableType.LibraryEmployees, UserRole.Head), new HashSet<Operation> { Operation.Select, Operation.Insert, Operation.Update, Operation.Delete } },

                // Таблица "Выдача/возврат книги"
                { (TableType.BookIssues, UserRole.Reader), new HashSet<Operation> { Operation.Select, Operation.Update } }, // Только свои записи
                { (TableType.BookIssues, UserRole.Librarian), new HashSet<Operation> { Operation.Select, Operation.Insert, Operation.Update } },
                { (TableType.BookIssues, UserRole.Head), new HashSet<Operation> { Operation.Select, Operation.Insert, Operation.Update, Operation.Delete } }
            };

            // Проверка разрешения на операцию
            public static bool HasPermission(TableType table, UserRole role, Operation operation)
            {
                if (_accessMatrix.ContainsKey((table, role)))
                {
                    return _accessMatrix[(table, role)].Contains(operation);
                }
                return false;
            }

            // Получение отображаемого имени роли
            public static string GetRoleDisplayName(UserRole role)
            {
                return role switch
                {
                    UserRole.Reader => "Читатель",
                    UserRole.Librarian => "Работник библиотеки",
                    UserRole.Head => "Заведующий",
                    _ => "Неизвестная роль"
                };
            }

            // Получение отображаемого имени таблицы
            public static string GetTableDisplayName(TableType table)
            {
                return table switch
                {
                    TableType.Books => "Книги",
                    TableType.Readers => "Читатель",
                    TableType.BookCopies => "Экземпляры книги",
                    TableType.LibraryEmployees => "Работник библиотеки",
                    TableType.BookIssues => "Выдача/возврат книги",
                    TableType.AllTables => "Все таблицы",
                    _ => "Неизвестная таблица"
                };
            }

            // Преобразование имени таблицы в TableType
            public static TableType GetTableTypeFromName(string tableName)
            {
                return tableName switch
                {
                    "Книги" => TableType.Books,
                    "Читатель" => TableType.Readers,
                    "Экземпляры книги" => TableType.BookCopies,
                    "Работник библиотеки" => TableType.LibraryEmployees,
                    "Выдача/возврат книги" => TableType.BookIssues,
                    _ => TableType.AllTables
                };
            }

            // Проверка специальных условий для Читателя (только свои записи)
            public static bool IsReaderAccessRestricted(TableType table, UserRole role)
            {
                return role == UserRole.Reader && (table == TableType.Readers || table == TableType.BookIssues);
            }
        }

        // ========== ОСНОВНЫЕ ПЕРЕМЕННЫЕ ==========

        private DataGridView dataGrid;
        private Label statusLabel;
        private TextBox searchBox;
        private ComboBox filterColumnBox;
        private string connectionString;
        private Panel loginPanel;
        private Panel tableSelectionPanel;
        private UserRole currentUserRole;
        private string currentUserLogin = ""; // Для идентификации читателя
        private TableType currentTableType;
        private string currentTableName = "";
        private DataTable originalDataTable;

        // ========== КОНСТРУКТОР ==========

        public Form1()
        {
            InitializeMainForm();
            ShowLoginScreen();
            LoadConnectionString();
        }

        private void InitializeMainForm()
        {
            // Настройка главной формы
            this.Text = "📚 Система управления библиотекой";
            this.Size = new Size(1300, 800);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Color.FromArgb(240, 245, 255);

            // ========== ПАНЕЛЬ ПОИСКА И ФИЛЬТРОВ ==========
            Panel searchPanel = new Panel();
            searchPanel.Dock = DockStyle.Top;
            searchPanel.Height = 90;
            searchPanel.BackColor = Color.FromArgb(70, 130, 180);
            searchPanel.Visible = false;

            Label searchLabel = new Label();
            searchLabel.Text = "🔍 Поиск:";
            searchLabel.Location = new Point(20, 15);
            searchLabel.Size = new Size(60, 20);
            searchLabel.Font = new Font("Segoe UI", 9, FontStyle.Bold);
            searchLabel.ForeColor = Color.White;

            searchBox = new TextBox();
            searchBox.Location = new Point(90, 12);
            searchBox.Size = new Size(250, 26);
            searchBox.Font = new Font("Segoe UI", 9);
            searchBox.TextChanged += SearchBox_TextChanged;

            Label filterLabel = new Label();
            filterLabel.Text = "Фильтр по:";
            filterLabel.Location = new Point(20, 50);
            filterLabel.Size = new Size(70, 20);
            filterLabel.Font = new Font("Segoe UI", 9, FontStyle.Bold);
            filterLabel.ForeColor = Color.White;

            filterColumnBox = new ComboBox();
            filterColumnBox.Location = new Point(90, 48);
            filterColumnBox.Size = new Size(150, 26);
            filterColumnBox.Font = new Font("Segoe UI", 9);
            filterColumnBox.DropDownStyle = ComboBoxStyle.DropDownList;

            Button btnClearSearch = new Button();
            btnClearSearch.Text = "Очистить";
            btnClearSearch.Location = new Point(350, 12);
            btnClearSearch.Size = new Size(80, 26);
            btnClearSearch.Font = new Font("Segoe UI", 9);
            btnClearSearch.BackColor = Color.White;
            btnClearSearch.Click += BtnClearSearch_Click;

            Button btnAdvancedFilter = new Button();
            btnAdvancedFilter.Text = "Расширенный фильтр";
            btnAdvancedFilter.Location = new Point(250, 48);
            btnAdvancedFilter.Size = new Size(150, 26);
            btnAdvancedFilter.Font = new Font("Segoe UI", 9);
            btnAdvancedFilter.BackColor = Color.White;
            btnAdvancedFilter.Click += BtnAdvancedFilter_Click;

            searchPanel.Controls.Add(searchLabel);
            searchPanel.Controls.Add(searchBox);
            searchPanel.Controls.Add(filterLabel);
            searchPanel.Controls.Add(filterColumnBox);
            searchPanel.Controls.Add(btnClearSearch);
            searchPanel.Controls.Add(btnAdvancedFilter);

            // ========== ПАНЕЛЬ УПРАВЛЕНИЯ ==========
            Panel controlPanel = new Panel();
            controlPanel.Dock = DockStyle.Top;
            controlPanel.Height = 60;
            controlPanel.BackColor = Color.FromArgb(30, 144, 255);
            controlPanel.Visible = false;

            Button btnRefresh = new Button();
            btnRefresh.Text = "🔄 Обновить";
            btnRefresh.Location = new Point(20, 15);
            btnRefresh.Size = new Size(100, 30);
            btnRefresh.Font = new Font("Segoe UI", 9, FontStyle.Bold);
            btnRefresh.BackColor = Color.White;
            btnRefresh.Click += BtnRefresh_Click;

            Button btnBackToTables = new Button();
            btnBackToTables.Text = "📋 Выбор таблиц";
            btnBackToTables.Location = new Point(130, 15);
            btnBackToTables.Size = new Size(120, 30);
            btnBackToTables.Font = new Font("Segoe UI", 9, FontStyle.Bold);
            btnBackToTables.BackColor = Color.White;
            btnBackToTables.Click += BtnBackToTables_Click;

            Button btnAdd = new Button();
            btnAdd.Text = "➕ Добавить";
            btnAdd.Location = new Point(260, 15);
            btnAdd.Size = new Size(100, 30);
            btnAdd.Font = new Font("Segoe UI", 9, FontStyle.Bold);
            btnAdd.BackColor = Color.FromArgb(40, 167, 69);
            btnAdd.ForeColor = Color.White;
            btnAdd.Click += BtnAdd_Click;

            Button btnEdit = new Button();
            btnEdit.Text = "✏️ Редактировать";
            btnEdit.Location = new Point(370, 15);
            btnEdit.Size = new Size(120, 30);
            btnEdit.Font = new Font("Segoe UI", 9, FontStyle.Bold);
            btnEdit.BackColor = Color.FromArgb(255, 193, 7);
            btnEdit.ForeColor = Color.Black;
            btnEdit.Click += BtnEdit_Click;

            Button btnDelete = new Button();
            btnDelete.Text = "🗑️ Удалить";
            btnDelete.Location = new Point(500, 15);
            btnDelete.Size = new Size(100, 30);
            btnDelete.Font = new Font("Segoe UI", 9, FontStyle.Bold);
            btnDelete.BackColor = Color.FromArgb(220, 53, 69);
            btnDelete.ForeColor = Color.White;
            btnDelete.Click += BtnDelete_Click;

            controlPanel.Controls.Add(btnRefresh);
            controlPanel.Controls.Add(btnBackToTables);
            controlPanel.Controls.Add(btnAdd);
            controlPanel.Controls.Add(btnEdit);
            controlPanel.Controls.Add(btnDelete);

            // ========== ТАБЛИЦА ДАННЫХ ==========
            dataGrid = new DataGridView();
            dataGrid.Dock = DockStyle.Fill;
            dataGrid.ReadOnly = true;
            dataGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            dataGrid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
            dataGrid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            dataGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            dataGrid.Font = new Font("Segoe UI", 9);
            dataGrid.BackgroundColor = Color.White;
            dataGrid.Visible = false;
            dataGrid.CellFormatting += DataGrid_CellFormatting;
            dataGrid.ColumnHeaderMouseClick += DataGrid_ColumnHeaderMouseClick;

            // ========== СТАТУСНАЯ ПАНЕЛЬ ==========
            statusLabel = new Label();
            statusLabel.Dock = DockStyle.Bottom;
            statusLabel.Height = 30;
            statusLabel.Text = "Добро пожаловать в систему управления библиотекой";
            statusLabel.BackColor = Color.FromArgb(70, 130, 180);
            statusLabel.ForeColor = Color.White;
            statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            statusLabel.Padding = new Padding(10, 0, 0, 0);
            statusLabel.Font = new Font("Segoe UI", 9, FontStyle.Bold);

            // ========== ПАНЕЛЬ ВЫБОРА ТАБЛИЦ ==========
            tableSelectionPanel = new Panel();
            tableSelectionPanel.Dock = DockStyle.Fill;
            tableSelectionPanel.BackColor = Color.FromArgb(240, 245, 255);
            tableSelectionPanel.Visible = false;

            // ========== ПАНЕЛЬ ВХОДА ==========
            loginPanel = new Panel();
            loginPanel.Dock = DockStyle.Fill;
            loginPanel.BackColor = Color.FromArgb(240, 245, 255);

            // ========== РАЗМЕЩЕНИЕ ЭЛЕМЕНТОВ ==========
            this.Controls.Add(dataGrid);
            this.Controls.Add(controlPanel);
            this.Controls.Add(searchPanel);
            this.Controls.Add(tableSelectionPanel);
            this.Controls.Add(loginPanel);
            this.Controls.Add(statusLabel);
        }

        private Button CreateLoginButton(string text, int x, int y, UserRole role)
        {
            Button button = new Button();
            button.Text = text;
            button.Location = new Point(x, y);
            button.Size = new Size(200, 60);
            button.Font = new Font("Segoe UI", 12, FontStyle.Bold);
            button.BackColor = Color.FromArgb(30, 144, 255);
            button.ForeColor = Color.White;
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.Cursor = Cursors.Hand;
            button.Tag = role;
            button.Click += LoginButton_Click;
            return button;
        }

        private Button CreateTableButton(string text, int x, int y, TableType tableType)
        {
            Button button = new Button();
            button.Text = text;
            button.Location = new Point(x, y);
            button.Size = new Size(300, 50);
            button.Font = new Font("Segoe UI", 11, FontStyle.Bold);

            // Проверяем доступность таблицы для текущей роли
            bool hasAccess = AccessManager.HasPermission(tableType, currentUserRole, Operation.Select) ||
                            tableType == TableType.AllTables;

            button.Enabled = hasAccess;
            button.BackColor = hasAccess ? Color.White : Color.LightGray;
            button.ForeColor = hasAccess ? Color.FromArgb(30, 144, 255) : Color.Gray;
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderColor = hasAccess ? Color.FromArgb(30, 144, 255) : Color.Gray;
            button.FlatAppearance.BorderSize = 2;
            button.Cursor = hasAccess ? Cursors.Hand : Cursors.No;
            button.Tag = tableType;
            if (hasAccess)
                button.Click += TableButton_Click;
            return button;
        }

        // ========== ОБРАБОТЧИКИ СОБЫТИЙ ==========

        private void LoginButton_Click(object sender, EventArgs e)
        {
            Button button = (Button)sender;
            currentUserRole = (UserRole)button.Tag;

            // Для читателя запрашиваем логин
            if (currentUserRole == UserRole.Reader)
            {
                using (var loginForm = new Form())
                {
                    loginForm.Text = "Вход для читателя";
                    loginForm.Size = new Size(300, 200);
                    loginForm.StartPosition = FormStartPosition.CenterParent;

                    Label lblLogin = new Label { Text = "Введите ваш читательский билет:", Location = new Point(20, 20), Size = new Size(250, 20) };
                    TextBox txtLogin = new TextBox { Location = new Point(20, 50), Size = new Size(240, 25) };
                    Button btnOk = new Button { Text = "OK", Location = new Point(100, 100), Size = new Size(80, 30) };

                    btnOk.Click += (s, ev) =>
                    {
                        if (!string.IsNullOrWhiteSpace(txtLogin.Text))
                        {
                            currentUserLogin = txtLogin.Text.Trim();
                            loginForm.DialogResult = DialogResult.OK;
                            loginForm.Close();
                        }
                        else
                        {
                            MessageBox.Show("Введите номер читательского билета", "Ошибка",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                    };

                    loginForm.Controls.AddRange(new Control[] { lblLogin, txtLogin, btnOk });

                    if (loginForm.ShowDialog() != DialogResult.OK)
                        return;
                }
            }

            string roleName = AccessManager.GetRoleDisplayName(currentUserRole);
            string welcomeMessage = $"Добро пожаловать, {roleName}!";

            if (currentUserRole == UserRole.Reader)
                welcomeMessage += $"\nЧитательский билет: {currentUserLogin}";

            MessageBox.Show(welcomeMessage, "Вход выполнен",
                MessageBoxButtons.OK, MessageBoxIcon.Information);

            ShowTableSelection();
        }

        private void TableButton_Click(object sender, EventArgs e)
        {
            Button button = (Button)sender;
            TableType tableType = (TableType)button.Tag;

            if (tableType == TableType.AllTables)
            {
                ShowAllTables();
            }
            else
            {
                LoadTable(tableType);
            }
        }

        private void SearchBox_TextChanged(object sender, EventArgs e)
        {
            FilterData(searchBox.Text);
        }

        private void BtnClearSearch_Click(object sender, EventArgs e)
        {
            searchBox.Text = "";
            filterColumnBox.SelectedIndex = -1;
            RefreshCurrentTable();
        }

        private void BtnRefresh_Click(object sender, EventArgs e)
        {
            RefreshCurrentTable();
        }

        private void BtnBackToTables_Click(object sender, EventArgs e)
        {
            ShowTableSelection();
        }

        private void BtnAdd_Click(object sender, EventArgs e)
        {
            // Проверяем право на добавление
            if (!AccessManager.HasPermission(currentTableType, currentUserRole, Operation.Insert))
            {
                MessageBox.Show("У вас нет прав для добавления записей в эту таблицу.", "Доступ запрещен",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            ShowAddForm();
        }

        private void BtnEdit_Click(object sender, EventArgs e)
        {
            // Проверяем право на редактирование
            if (!AccessManager.HasPermission(currentTableType, currentUserRole, Operation.Update))
            {
                MessageBox.Show("У вас нет прав для редактирования записей в этой таблице.", "Доступ запрещен",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // Для читателя в таблице выдачи/возврата - особый случай (только продление)
            if (currentUserRole == UserRole.Reader && currentTableType == TableType.BookIssues)
            {
                ExtendBookLoan();
            }
            else
            {
                ShowEditForm();
            }
        }

        private void BtnDelete_Click(object sender, EventArgs e)
        {
            // Проверяем право на удаление
            if (!AccessManager.HasPermission(currentTableType, currentUserRole, Operation.Delete))
            {
                MessageBox.Show("У вас нет прав для удаления записей из этой таблицы.", "Доступ запрещен",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            DeleteSelectedRecord();
        }

        private void BtnLogout_Click(object sender, EventArgs e)
        {
            currentUserRole = UserRole.Reader; // Сбрасываем на роль по умолчанию
            currentUserLogin = "";
            currentTableType = TableType.AllTables;
            currentTableName = "";
            ShowLoginScreen();
        }

        private void BtnAdvancedFilter_Click(object sender, EventArgs e)
        {
            ShowAdvancedFilterForm();
        }

        private void DataGrid_ColumnHeaderMouseClick(object sender, DataGridViewCellMouseEventArgs e)
        {
            SortDataGrid(e.ColumnIndex);
        }

        // ========== ОСНОВНЫЕ МЕТОДЫ ==========

        private void LoadConnectionString()
        {
            connectionString = "Host=localhost;Port=5432;Database=postgres;Username=postgres;Password=12345678";
        }

        private void ShowLoginScreen()
        {
            loginPanel.Visible = true;
            tableSelectionPanel.Visible = false;
            dataGrid.Visible = false;

            // Очищаем и заполняем панель входа
            loginPanel.Controls.Clear();

            Label loginLabel = new Label();
            loginLabel.Text = "БИБЛИОТЭКА";
            loginLabel.Font = new Font("Segoe UI", 20, FontStyle.Bold);
            loginLabel.ForeColor = Color.FromArgb(30, 144, 255);
            loginLabel.Size = new Size(400, 50);
            loginLabel.Location = new Point(450, 100);
            loginLabel.TextAlign = ContentAlignment.MiddleCenter;

            Button btnReader = CreateLoginButton("Читатель", 550, 200, UserRole.Reader);
            Button btnLibrarian = CreateLoginButton("Библиотекарь", 550, 270, UserRole.Librarian);
            Button btnManager = CreateLoginButton("Заведующий", 550, 340, UserRole.Head);

            Label infoLabel = new Label();
            infoLabel.Text = "Выберите роль для входа в систему";
            infoLabel.Font = new Font("Segoe UI", 11);
            infoLabel.ForeColor = Color.Gray;
            infoLabel.Size = new Size(400, 30);
            infoLabel.Location = new Point(450, 420);
            infoLabel.TextAlign = ContentAlignment.MiddleCenter;

            loginPanel.Controls.Add(loginLabel);
            loginPanel.Controls.Add(btnReader);
            loginPanel.Controls.Add(btnLibrarian);
            loginPanel.Controls.Add(btnManager);
            loginPanel.Controls.Add(infoLabel);

            foreach (Control control in this.Controls)
            {
                if (control is Panel panel && panel != loginPanel)
                {
                    if (panel.Dock == DockStyle.Top && panel.Height <= 100)
                        panel.Visible = false;
                }
            }

            statusLabel.Text = "Выберите роль для входа в систему";
        }

        private void ShowTableSelection()
        {
            loginPanel.Visible = false;
            tableSelectionPanel.Visible = true;
            dataGrid.Visible = false;
            currentTableType = TableType.AllTables;
            currentTableName = "";

            // Очищаем панель и добавляем кнопки с учетом доступа
            tableSelectionPanel.Controls.Clear();

            Label tableSelectionLabel = new Label();
            tableSelectionLabel.Text = $"ВЫБЕРИТЕ ТАБЛИЦУ ДЛЯ РАБОТЫ\n({AccessManager.GetRoleDisplayName(currentUserRole)})";
            tableSelectionLabel.Font = new Font("Segoe UI", 16, FontStyle.Bold);
            tableSelectionLabel.ForeColor = Color.FromArgb(30, 144, 255);
            tableSelectionLabel.Size = new Size(400, 80);
            tableSelectionLabel.Location = new Point(450, 50);
            tableSelectionLabel.TextAlign = ContentAlignment.MiddleCenter;

            // Кнопки для выбора таблиц с учетом роли
            Button btnTableBooks = CreateTableButton("Книги", 500, 120, TableType.Books);
            Button btnTableReaders = CreateTableButton("Читатели", 500, 180, TableType.Readers);
            Button btnTableEmployees = CreateTableButton("Работники библиотеки", 500, 240, TableType.LibraryEmployees);
            Button btnTableCopies = CreateTableButton("Экземпляры книг", 500, 300, TableType.BookCopies);
            Button btnTableIssues = CreateTableButton("Выдача/возврат книг", 500, 360, TableType.BookIssues);

            Button btnLogout = new Button();
            btnLogout.Text = "Выйти из системы";
            btnLogout.Location = new Point(500, 480);
            btnLogout.Size = new Size(300, 35);
            btnLogout.Font = new Font("Segoe UI", 10, FontStyle.Bold);
            btnLogout.BackColor = Color.FromArgb(220, 53, 69);
            btnLogout.ForeColor = Color.White;
            btnLogout.Click += BtnLogout_Click;

            tableSelectionPanel.Controls.Add(tableSelectionLabel);
            tableSelectionPanel.Controls.Add(btnTableBooks);
            tableSelectionPanel.Controls.Add(btnTableReaders);
            tableSelectionPanel.Controls.Add(btnTableEmployees);
            tableSelectionPanel.Controls.Add(btnTableCopies);
            tableSelectionPanel.Controls.Add(btnTableIssues);
            tableSelectionPanel.Controls.Add(btnLogout);

            foreach (Control control in this.Controls)
            {
                if (control is Panel panel && panel != tableSelectionPanel)
                {
                    if (panel.Dock == DockStyle.Top && panel.Height <= 100)
                        panel.Visible = false;
                }
            }

            statusLabel.Text = $"Текущий пользователь: {AccessManager.GetRoleDisplayName(currentUserRole)} | Выберите таблицу для работы";
        }

        private void ShowDataView()
        {
            loginPanel.Visible = false;
            tableSelectionPanel.Visible = false;
            dataGrid.Visible = true;

            foreach (Control control in this.Controls)
            {
                if (control is Panel panel)
                {
                    if (panel.Dock == DockStyle.Top && panel.Height <= 100)
                        panel.Visible = true;
                }
            }
        }

        private void LoadTable(TableType tableType)
        {
            string tableName = AccessManager.GetTableDisplayName(tableType);
            try
            {
                statusLabel.Text = $"Загрузка таблицы: {tableName}...";
                this.Cursor = Cursors.WaitCursor;

                using (var conn = new NpgsqlConnection(connectionString))
                {
                    conn.Open();

                    // Проверяем существование таблицы
                    var checkCmd = new NpgsqlCommand(
                        $"SELECT EXISTS (SELECT FROM information_schema.tables WHERE table_name = '{tableName}')",
                        conn);

                    bool tableExists = (bool)checkCmd.ExecuteScalar();

                    if (!tableExists)
                    {
                        MessageBox.Show($"Таблица '{tableName}' не найдена в базе данных.", "Ошибка",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }

                    // Формируем SQL запрос с учетом прав доступа
                    string sqlQuery = $"SELECT * FROM \"{tableName}\"";

                    // Для читателя применяем ограничения
                    if (AccessManager.IsReaderAccessRestricted(tableType, currentUserRole))
                    {
                        if (tableType == TableType.Readers)
                        {
                            // Читатель видит только свои данные
                            sqlQuery += $" WHERE \"ЧитательскийБилет\" = '{currentUserLogin}'";
                        }
                        else if (tableType == TableType.BookIssues)
                        {
                            // Читатель видит только свои записи о выдаче
                            sqlQuery += $" WHERE \"Читатель\" = '{currentUserLogin}'";
                        }
                    }

                    var cmd = new NpgsqlCommand(sqlQuery, conn);
                    var adapter = new NpgsqlDataAdapter(cmd);
                    originalDataTable = new DataTable();
                    adapter.Fill(originalDataTable);

                    dataGrid.DataSource = originalDataTable;
                    currentTableType = tableType;
                    currentTableName = tableName;
                    ShowDataView();

                    // Применяем ограничения доступа к интерфейсу
                    ApplyAccessControl();

                    // Заполняем ComboBox для фильтрации
                    filterColumnBox.Items.Clear();
                    filterColumnBox.Items.Add("Все столбцы");
                    foreach (DataColumn column in originalDataTable.Columns)
                    {
                        filterColumnBox.Items.Add(column.ColumnName);
                    }
                    filterColumnBox.SelectedIndex = 0;

                    statusLabel.Text = $"{AccessManager.GetRoleDisplayName(currentUserRole)} | Таблица: {tableName} | Записей: {originalDataTable.Rows.Count} | {DateTime.Now:HH:mm:ss}";
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка загрузки таблицы '{tableName}': {ex.Message}", "Ошибка",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                statusLabel.Text = "Ошибка загрузки данных";
            }
            finally
            {
                this.Cursor = Cursors.Default;
            }
        }

        private void ApplyAccessControl()
        {
            // Находим панель управления и кнопки
            Panel controlPanel = null;
            Button btnAdd = null;
            Button btnEdit = null;
            Button btnDelete = null;

            foreach (Control control in this.Controls)
            {
                if (control is Panel panel && panel.Dock == DockStyle.Top && panel.Height == 60)
                {
                    controlPanel = panel;
                    foreach (Control c in panel.Controls)
                    {
                        if (c is Button button)
                        {
                            if (button.Text.Contains("Добавить")) btnAdd = button;
                            else if (button.Text.Contains("Редактировать")) btnEdit = button;
                            else if (button.Text.Contains("Удалить")) btnDelete = button;
                        }
                    }
                    break;
                }
            }

            if (controlPanel == null) return;

            // Настраиваем видимость и доступность кнопок в зависимости от прав
            bool canInsert = AccessManager.HasPermission(currentTableType, currentUserRole, Operation.Insert);
            bool canUpdate = AccessManager.HasPermission(currentTableType, currentUserRole, Operation.Update);
            bool canDelete = AccessManager.HasPermission(currentTableType, currentUserRole, Operation.Delete);

            if (btnAdd != null)
            {
                btnAdd.Enabled = canInsert;
                btnAdd.Visible = canInsert;
            }

            if (btnEdit != null)
            {
                btnEdit.Enabled = canUpdate;
                btnEdit.Visible = canUpdate;

                // Для читателя в таблице выдачи/возврата меняем текст кнопки
                if (currentUserRole == UserRole.Reader && currentTableType == TableType.BookIssues)
                {
                    btnEdit.Text = "↷ Продлить книгу";
                    btnEdit.BackColor = Color.FromArgb(23, 162, 184);
                }
                else
                {
                    btnEdit.Text = "✏️ Редактировать";
                    btnEdit.BackColor = Color.FromArgb(255, 193, 7);
                }
            }

            if (btnDelete != null)
            {
                btnDelete.Enabled = canDelete;
                btnDelete.Visible = canDelete;
            }
        }

        private void ShowAllTables()
        {
            try
            {
                statusLabel.Text = "Загрузка информации о таблицах...";
                this.Cursor = Cursors.WaitCursor;

                using (var conn = new NpgsqlConnection(connectionString))
                {
                    conn.Open();

                    // Получаем только те таблицы, к которым есть доступ
                    var cmd = new NpgsqlCommand(@"
                        SELECT 
                            table_name as 'Название таблицы',
                            (SELECT count(*) FROM information_schema.columns 
                             WHERE table_name = t.table_name) as 'Кол-во столбцов',
                            (SELECT count(*) FROM information_schema.table_constraints 
                             WHERE table_name = t.table_name AND constraint_type = 'PRIMARY KEY') as 'Первичные ключи',
                            (SELECT count(*) FROM information_schema.table_constraints 
                             WHERE table_name = t.table_name AND constraint_type = 'FOREIGN KEY') as 'Внешние ключи',
                            (SELECT count(*) FROM information_schema.table_privileges 
                             WHERE table_name = t.table_name AND privilege_type = 'SELECT') as 'Доступ на чтение'
                        FROM information_schema.tables t
                        WHERE table_schema = 'public'
                        ORDER BY table_name
                    ", conn);

                    var adapter = new NpgsqlDataAdapter(cmd);
                    originalDataTable = new DataTable();
                    adapter.Fill(originalDataTable);

                    dataGrid.DataSource = originalDataTable;
                    currentTableType = TableType.AllTables;
                    currentTableName = "Все таблицы";
                    ShowDataView();

                    // Для режима "Все таблицы" скрываем кнопки добавления/редактирования/удаления
                    Panel controlPanel = null;
                    foreach (Control control in this.Controls)
                    {
                        if (control is Panel panel && panel.Dock == DockStyle.Top && panel.Height == 60)
                        {
                            controlPanel = panel;
                            foreach (Control c in panel.Controls)
                            {
                                if (c is Button button &&
                                    (button.Text.Contains("Добавить") ||
                                     button.Text.Contains("Редактировать") ||
                                     button.Text.Contains("Удалить")))
                                {
                                    button.Visible = false;
                                }
                            }
                            break;
                        }
                    }

                    statusLabel.Text = $"{AccessManager.GetRoleDisplayName(currentUserRole)} | Все таблицы: {originalDataTable.Rows.Count} шт. | {DateTime.Now:HH:mm:ss}";
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка: {ex.Message}", "Ошибка",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                this.Cursor = Cursors.Default;
            }
        }

        private void RefreshCurrentTable()
        {
            if (currentTableType == TableType.AllTables)
            {
                ShowAllTables();
            }
            else if (currentTableType != TableType.AllTables)
            {
                LoadTable(currentTableType);
            }
        }

        private void FilterData(string searchText)
        {
            if (originalDataTable == null) return;

            if (string.IsNullOrWhiteSpace(searchText))
            {
                dataGrid.DataSource = originalDataTable;
                statusLabel.Text = $"{AccessManager.GetRoleDisplayName(currentUserRole)} | Таблица: {currentTableName} | Записей: {originalDataTable.Rows.Count}";
            }
            else
            {
                try
                {
                    string filter = "";
                    if (filterColumnBox.SelectedIndex <= 0 || filterColumnBox.SelectedItem.ToString() == "Все столбцы")
                    {
                        // Фильтр по всем столбцам
                        foreach (DataColumn column in originalDataTable.Columns)
                        {
                            if (!string.IsNullOrEmpty(filter))
                                filter += " OR ";
                            filter += $"CONVERT([{column.ColumnName}], 'System.String') LIKE '%{searchText}%'";
                        }
                    }
                    else
                    {
                        // Фильтр по выбранному столбцу
                        string columnName = filterColumnBox.SelectedItem.ToString();
                        filter = $"CONVERT([{columnName}], 'System.String') LIKE '%{searchText}%'";
                    }

                    var filteredRows = originalDataTable.Select(filter);

                    if (filteredRows.Length > 0)
                    {
                        var filteredTable = filteredRows.CopyToDataTable();
                        dataGrid.DataSource = filteredTable;
                        statusLabel.Text = $"{AccessManager.GetRoleDisplayName(currentUserRole)} | Таблица: {currentTableName} | Найдено: {filteredRows.Length} записей";
                    }
                    else
                    {
                        dataGrid.DataSource = null;
                        statusLabel.Text = $"{AccessManager.GetRoleDisplayName(currentUserRole)} | Таблица: {currentTableName} | Ничего не найдено";
                    }
                }
                catch
                {
                    dataGrid.DataSource = originalDataTable;
                }
            }
        }

        private void SortDataGrid(int columnIndex)
        {
            if (dataGrid.DataSource is DataTable dt && dt.Rows.Count > 0)
            {
                string columnName = dt.Columns[columnIndex].ColumnName;
                string sortDirection = "ASC";

                // Определяем направление сортировки
                if (dt.DefaultView.Sort == columnName + " ASC")
                    sortDirection = "DESC";

                dt.DefaultView.Sort = columnName + " " + sortDirection;
                dataGrid.DataSource = dt.DefaultView;

                statusLabel.Text = $"{AccessManager.GetRoleDisplayName(currentUserRole)} | Таблица: {currentTableName} | Сортировка: {columnName} ({sortDirection})";
            }
        }

        // ========== МЕТОДЫ ДЛЯ РАБОТЫ С ДАННЫМИ ==========

        private void ShowAddForm()
        {
            if (string.IsNullOrEmpty(currentTableName) || currentTableType == TableType.AllTables)
            {
                MessageBox.Show("Сначала выберите таблицу для добавления записи.", "Информация",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // Получаем информацию о структуре таблицы
            var columnInfo = GetTableColumnsInfo(currentTableName);
            if (columnInfo == null || columnInfo.Rows.Count == 0)
            {
                MessageBox.Show("Не удалось получить информацию о структуре таблицы.", "Ошибка",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            // Создаем форму для добавления
            Form addForm = new Form();
            addForm.Text = $"Добавление записи в таблицу: {currentTableName}";
            addForm.Size = new Size(500, 600);
            addForm.StartPosition = FormStartPosition.CenterParent;
            addForm.BackColor = Color.White;

            Panel panel = new Panel();
            panel.Dock = DockStyle.Fill;
            panel.AutoScroll = true;

            int yPos = 20;
            Dictionary<string, Control> inputControls = new Dictionary<string, Control>();

            foreach (DataRow row in columnInfo.Rows)
            {
                string columnName = row["column_name"].ToString();
                string dataType = row["data_type"].ToString().ToLower();
                bool isNullable = row["is_nullable"].ToString() == "YES";
                bool isIdentity = row["is_identity"].ToString() == "YES";
                bool hasDefault = !string.IsNullOrEmpty(row["column_default"]?.ToString());

                // Пропускаем auto-increment поля
                if (isIdentity) continue;

                Label label = new Label();
                label.Text = $"{columnName} ({dataType}){(isNullable ? "" : " *")}:";
                label.Location = new Point(20, yPos);
                label.Size = new Size(250, 20);
                label.Font = new Font("Segoe UI", 9);

                Control inputControl = CreateInputControl(dataType);
                inputControl.Location = new Point(280, yPos);
                inputControl.Size = new Size(180, 25);
                inputControl.Font = new Font("Segoe UI", 9);
                inputControl.Tag = columnName;
                inputControl.Name = columnName;

                // Если есть значение по умолчанию, устанавливаем его
                if (hasDefault && inputControl is TextBox textBox)
                {
                    string defaultValue = row["column_default"].ToString();
                    // Убираем кавычки и приведения типа
                    if (defaultValue.Contains("'"))
                    {
                        defaultValue = defaultValue.Split('\'')[1];
                    }
                    else if (defaultValue.Contains("::"))
                    {
                        defaultValue = defaultValue.Split(':')[0];
                    }
                    textBox.Text = defaultValue;
                }

                panel.Controls.Add(label);
                panel.Controls.Add(inputControl);
                inputControls[columnName] = inputControl;

                yPos += 35;
            }

            if (inputControls.Count == 0)
            {
                MessageBox.Show("Все поля таблицы являются auto-increment или не могут быть заполнены.", "Информация",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            Button btnSave = new Button();
            btnSave.Text = "💾 Сохранить";
            btnSave.Location = new Point(150, yPos + 20);
            btnSave.Size = new Size(100, 35);
            btnSave.Font = new Font("Segoe UI", 10, FontStyle.Bold);
            btnSave.BackColor = Color.FromArgb(40, 167, 69);
            btnSave.ForeColor = Color.White;
            btnSave.Click += (s, e) => SaveNewRecord(addForm, inputControls);

            Button btnCancel = new Button();
            btnCancel.Text = "❌ Отмена";
            btnCancel.Location = new Point(270, yPos + 20);
            btnCancel.Size = new Size(100, 35);
            btnCancel.Font = new Font("Segoe UI", 10, FontStyle.Bold);
            btnCancel.BackColor = Color.FromArgb(108, 117, 125);
            btnCancel.ForeColor = Color.White;
            btnCancel.Click += (s, e) => addForm.Close();

            panel.Controls.Add(btnSave);
            panel.Controls.Add(btnCancel);
            addForm.Controls.Add(panel);

            addForm.ShowDialog();
        }

        private Control CreateInputControl(string dataType)
        {
            if (dataType.Contains("int") || dataType.Contains("numeric") || dataType.Contains("serial"))
            {
                return new NumericUpDown();
            }
            else if (dataType.Contains("bool"))
            {
                return new CheckBox();
            }
            else if (dataType.Contains("date") || dataType.Contains("timestamp"))
            {
                DateTimePicker picker = new DateTimePicker();
                picker.Format = DateTimePickerFormat.Short;
                return picker;
            }
            else
            {
                return new TextBox();
            }
        }

        private DataTable GetTableColumnsInfo(string tableName)
        {
            try
            {
                using (var conn = new NpgsqlConnection(connectionString))
                {
                    conn.Open();

                    var cmd = new NpgsqlCommand($@"
                        SELECT 
                            column_name,
                            data_type,
                            is_nullable,
                            column_default,
                            is_identity
                        FROM information_schema.columns 
                        WHERE table_name = '{tableName}'
                        ORDER BY ordinal_position
                    ", conn);

                    var adapter = new NpgsqlDataAdapter(cmd);
                    var dt = new DataTable();
                    adapter.Fill(dt);

                    return dt;
                }
            }
            catch
            {
                return null;
            }
        }

        private void SaveNewRecord(Form form, Dictionary<string, Control> inputControls)
        {
            try
            {
                using (var conn = new NpgsqlConnection(connectionString))
                {
                    conn.Open();

                    // Формируем SQL оператор INSERT
                    List<string> columns = new List<string>();
                    List<string> values = new List<string>();

                    foreach (var entry in inputControls)
                    {
                        string columnName = entry.Key;
                        Control control = entry.Value;

                        string value = GetControlValue(control);
                        if (value != null)
                        {
                            columns.Add($"\"{columnName}\"");
                            values.Add(value);
                        }
                    }

                    if (columns.Count == 0)
                    {
                        MessageBox.Show("Не заполнено ни одного поля.", "Ошибка",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }

                    string columnsStr = string.Join(", ", columns);
                    string valuesStr = string.Join(", ", values);

                    string insertSql = $"INSERT INTO \"{currentTableName}\" ({columnsStr}) VALUES ({valuesStr})";

                    var cmd = new NpgsqlCommand(insertSql, conn);
                    int rowsAffected = cmd.ExecuteNonQuery();

                    MessageBox.Show($"Запись успешно добавлена!\nДобавлено записей: {rowsAffected}", "Успех",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);

                    form.Close();
                    RefreshCurrentTable();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка при добавлении записи: {ex.Message}", "Ошибка",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private string GetControlValue(Control control)
        {
            if (control is TextBox textBox)
            {
                if (string.IsNullOrWhiteSpace(textBox.Text))
                    return null;
                return $"'{textBox.Text.Replace("'", "''")}'";
            }
            else if (control is NumericUpDown numeric)
            {
                return numeric.Value.ToString();
            }
            else if (control is CheckBox checkBox)
            {
                return checkBox.Checked ? "TRUE" : "FALSE";
            }
            else if (control is DateTimePicker datePicker)
            {
                return $"'{datePicker.Value:yyyy-MM-dd}'";
            }
            else if (control is ComboBox comboBox && comboBox.SelectedItem != null)
            {
                return $"'{comboBox.SelectedItem.ToString().Replace("'", "''")}'";
            }

            return null;
        }

        private void ShowEditForm()
        {
            if (dataGrid.CurrentRow == null)
            {
                MessageBox.Show("Выберите запись для редактирования.", "Информация",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (string.IsNullOrEmpty(currentTableName) || currentTableType == TableType.AllTables)
            {
                MessageBox.Show("Сначала выберите таблицу для редактирования.", "Информация",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            try
            {
                DataGridViewRow selectedRow = dataGrid.CurrentRow;

                // Получаем значения всех столбцов
                Dictionary<string, string> currentValues = new Dictionary<string, string>();
                for (int i = 0; i < dataGrid.Columns.Count; i++)
                {
                    string columnName = dataGrid.Columns[i].HeaderText;
                    object value = selectedRow.Cells[i].Value;
                    currentValues[columnName] = value?.ToString() ?? "";
                }

                // Создаем форму редактирования
                Form editForm = new Form();
                editForm.Text = $"Редактирование записи в таблице: {currentTableName}";
                editForm.Size = new Size(500, 600);
                editForm.StartPosition = FormStartPosition.CenterParent;
                editForm.BackColor = Color.White;

                Panel panel = new Panel();
                panel.Dock = DockStyle.Fill;
                panel.AutoScroll = true;

                int yPos = 20;
                Dictionary<string, Control> inputControls = new Dictionary<string, Control>();

                // Получаем информацию о столбцах
                var columnInfo = GetTableColumnsInfo(currentTableName);
                var primaryKeys = GetPrimaryKeys(currentTableName);

                foreach (DataRow colInfo in columnInfo.Rows)
                {
                    string columnName = colInfo["column_name"].ToString();
                    string dataType = colInfo["data_type"].ToString().ToLower();
                    bool isIdentity = colInfo["is_identity"].ToString() == "YES";

                    // Пропускаем auto-increment поля
                    if (isIdentity) continue;

                    if (currentValues.ContainsKey(columnName))
                    {
                        Label label = new Label();
                        label.Text = $"{columnName} ({dataType}):";
                        label.Location = new Point(20, yPos);
                        label.Size = new Size(250, 20);
                        label.Font = new Font("Segoe UI", 9);

                        Control inputControl = CreateInputControl(dataType);
                        inputControl.Location = new Point(280, yPos);
                        inputControl.Size = new Size(180, 25);
                        inputControl.Font = new Font("Segoe UI", 9);
                        inputControl.Tag = columnName;

                        // Устанавливаем текущее значение
                        string currentValue = currentValues[columnName];
                        if (!string.IsNullOrEmpty(currentValue))
                        {
                            if (inputControl is TextBox textBox)
                                textBox.Text = currentValue;
                            else if (inputControl is NumericUpDown numeric && decimal.TryParse(currentValue, out decimal numValue))
                                numeric.Value = numValue;
                            else if (inputControl is CheckBox checkBox && bool.TryParse(currentValue, out bool boolValue))
                                checkBox.Checked = boolValue;
                            else if (inputControl is DateTimePicker datePicker && DateTime.TryParse(currentValue, out DateTime dateValue))
                                datePicker.Value = dateValue;
                        }

                        // Если это первичный ключ, делаем поле read-only
                        if (primaryKeys.Contains(columnName))
                        {
                            if (inputControl is TextBox textBoxPk)
                                textBoxPk.ReadOnly = true;
                            else if (inputControl is NumericUpDown numericPk)
                                numericPk.Enabled = false;
                        }

                        panel.Controls.Add(label);
                        panel.Controls.Add(inputControl);
                        inputControls[columnName] = inputControl;

                        yPos += 35;
                    }
                }

                Button btnSave = new Button();
                btnSave.Text = "💾 Сохранить изменения";
                btnSave.Location = new Point(150, yPos + 20);
                btnSave.Size = new Size(150, 35);
                btnSave.Font = new Font("Segoe UI", 10, FontStyle.Bold);
                btnSave.BackColor = Color.FromArgb(255, 193, 7);
                btnSave.ForeColor = Color.Black;
                btnSave.Click += (s, e) => SaveEditedRecord(editForm, inputControls, currentValues, primaryKeys);

                Button btnCancel = new Button();
                btnCancel.Text = "❌ Отмена";
                btnCancel.Location = new Point(320, yPos + 20);
                btnCancel.Size = new Size(100, 35);
                btnCancel.Font = new Font("Segoe UI", 10, FontStyle.Bold);
                btnCancel.BackColor = Color.FromArgb(108, 117, 125);
                btnCancel.ForeColor = Color.White;
                btnCancel.Click += (s, e) => editForm.Close();

                panel.Controls.Add(btnSave);
                panel.Controls.Add(btnCancel);
                editForm.Controls.Add(panel);

                editForm.ShowDialog();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка: {ex.Message}", "Ошибка",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private List<string> GetPrimaryKeys(string tableName)
        {
            try
            {
                using (var conn = new NpgsqlConnection(connectionString))
                {
                    conn.Open();

                    var cmd = new NpgsqlCommand($@"
                        SELECT 
                            kcu.column_name
                        FROM information_schema.table_constraints tc
                        JOIN information_schema.key_column_usage kcu 
                            ON tc.constraint_name = kcu.constraint_name
                        WHERE tc.table_name = '{tableName}' 
                            AND tc.constraint_type = 'PRIMARY KEY'
                    ", conn);

                    var adapter = new NpgsqlDataAdapter(cmd);
                    var dt = new DataTable();
                    adapter.Fill(dt);

                    List<string> primaryKeys = new List<string>();
                    foreach (DataRow row in dt.Rows)
                    {
                        primaryKeys.Add(row["column_name"].ToString());
                    }

                    return primaryKeys;
                }
            }
            catch
            {
                return new List<string>();
            }
        }

        private void SaveEditedRecord(Form form, Dictionary<string, Control> inputControls,
                                     Dictionary<string, string> oldValues, List<string> primaryKeys)
        {
            try
            {
                using (var conn = new NpgsqlConnection(connectionString))
                {
                    conn.Open();

                    // Формируем SQL оператор UPDATE
                    List<string> setClauses = new List<string>();

                    foreach (var entry in inputControls)
                    {
                        string columnName = entry.Key;
                        Control control = entry.Value;

                        // Пропускаем первичные ключи в SET части
                        if (primaryKeys.Contains(columnName)) continue;

                        string newValue = GetControlValue(control);
                        string oldValue = oldValues.ContainsKey(columnName) ? oldValues[columnName] : "";

                        // Проверяем, изменилось ли значение
                        if (newValue != null && (string.IsNullOrEmpty(oldValue) ||
                            newValue.Replace("'", "") != oldValue))
                        {
                            setClauses.Add($"\"{columnName}\" = {newValue}");
                        }
                    }

                    if (setClauses.Count == 0)
                    {
                        MessageBox.Show("Не изменено ни одного поля.", "Информация",
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }

                    // Формируем условие WHERE по первичным ключам
                    List<string> whereConditions = new List<string>();
                    foreach (string pk in primaryKeys)
                    {
                        if (oldValues.ContainsKey(pk))
                        {
                            whereConditions.Add($"\"{pk}\" = '{oldValues[pk].Replace("'", "''")}'");
                        }
                    }

                    if (whereConditions.Count == 0)
                    {
                        MessageBox.Show("Не удалось определить условие для обновления записи.", "Ошибка",
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }

                    string setClause = string.Join(", ", setClauses);
                    string whereClause = string.Join(" AND ", whereConditions);

                    string updateSql = $"UPDATE \"{currentTableName}\" SET {setClause} WHERE {whereClause}";

                    var cmd = new NpgsqlCommand(updateSql, conn);
                    int rowsAffected = cmd.ExecuteNonQuery();

                    MessageBox.Show($"Запись успешно обновлена!\nОбновлено записей: {rowsAffected}", "Успех",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);

                    form.Close();
                    RefreshCurrentTable();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка при обновлении записи: {ex.Message}", "Ошибка",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void DeleteSelectedRecord()
        {
            if (dataGrid.CurrentRow == null)
            {
                MessageBox.Show("Выберите запись для удаления.", "Информация",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (string.IsNullOrEmpty(currentTableName) || currentTableType == TableType.AllTables)
            {
                MessageBox.Show("Сначала выберите таблицу для удаления записи.", "Информация",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            DialogResult result = MessageBox.Show("Вы уверены, что хотите удалить выбранную запись?",
                "Подтверждение удаления", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);

            if (result == DialogResult.Yes)
            {
                try
                {
                    DataGridViewRow selectedRow = dataGrid.CurrentRow;

                    // Получаем первичные ключи
                    var primaryKeys = GetPrimaryKeys(currentTableName);
                    if (primaryKeys.Count == 0)
                    {
                        MessageBox.Show("Не удалось определить первичный ключ таблицы.", "Ошибка",
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }

                    // Формируем условие WHERE по первичным ключам
                    List<string> whereConditions = new List<string>();
                    foreach (string pk in primaryKeys)
                    {
                        object cellValue = selectedRow.Cells[pk]?.Value;
                        if (cellValue != null)
                        {
                            whereConditions.Add($"\"{pk}\" = '{cellValue.ToString().Replace("'", "''")}'");
                        }
                    }

                    if (whereConditions.Count == 0)
                    {
                        MessageBox.Show("Не удалось определить условие для удаления записи.", "Ошибка",
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }

                    string whereClause = string.Join(" AND ", whereConditions);

                    using (var conn = new NpgsqlConnection(connectionString))
                    {
                        conn.Open();

                        // Используем SQL оператор DELETE
                        string deleteSql = $"DELETE FROM \"{currentTableName}\" WHERE {whereClause}";

                        var cmd = new NpgsqlCommand(deleteSql, conn);
                        int rowsAffected = cmd.ExecuteNonQuery();

                        MessageBox.Show($"Запись успешно удалена!\nУдалено записей: {rowsAffected}", "Успех",
                            MessageBoxButtons.OK, MessageBoxIcon.Information);

                        RefreshCurrentTable();
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Ошибка при удалении записи: {ex.Message}", "Ошибка",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void ShowAdvancedFilterForm()
        {
            if (originalDataTable == null) return;

            Form filterForm = new Form();
            filterForm.Text = "Расширенный фильтр";
            filterForm.Size = new Size(400, 300);
            filterForm.StartPosition = FormStartPosition.CenterParent;

            ComboBox columnBox = new ComboBox();
            columnBox.Location = new Point(20, 30);
            columnBox.Size = new Size(150, 25);
            columnBox.DropDownStyle = ComboBoxStyle.DropDownList;

            ComboBox operatorBox = new ComboBox();
            operatorBox.Location = new Point(180, 30);
            operatorBox.Size = new Size(80, 25);
            operatorBox.Items.AddRange(new string[] { "=", "<>", ">", "<", ">=", "<=", "LIKE", "NOT LIKE" });
            operatorBox.SelectedIndex = 0;

            TextBox valueBox = new TextBox();
            valueBox.Location = new Point(270, 30);
            valueBox.Size = new Size(100, 25);

            foreach (DataColumn column in originalDataTable.Columns)
            {
                columnBox.Items.Add(column.ColumnName);
            }
            columnBox.SelectedIndex = 0;

            Button btnApply = new Button();
            btnApply.Text = "Применить фильтр";
            btnApply.Location = new Point(120, 80);
            btnApply.Size = new Size(150, 30);
            btnApply.Click += (s, e) =>
            {
                if (columnBox.SelectedItem == null || string.IsNullOrEmpty(valueBox.Text))
                {
                    MessageBox.Show("Заполните все поля фильтра.", "Ошибка",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                string columnName = columnBox.SelectedItem.ToString();
                string op = operatorBox.SelectedItem.ToString();
                string value = valueBox.Text;

                string filter = $"CONVERT([{columnName}], 'System.String') {op} '{value}'";
                if (op == "LIKE" || op == "NOT LIKE")
                    filter = $"[{columnName}] {op} '%{value}%'";

                try
                {
                    var filteredRows = originalDataTable.Select(filter);
                    if (filteredRows.Length > 0)
                    {
                        var filteredTable = filteredRows.CopyToDataTable();
                        dataGrid.DataSource = filteredTable;
                        statusLabel.Text = $"{AccessManager.GetRoleDisplayName(currentUserRole)} | Таблица: {currentTableName} | Найдено: {filteredRows.Length} записей";
                    }
                    else
                    {
                        dataGrid.DataSource = null;
                        statusLabel.Text = $"{AccessManager.GetRoleDisplayName(currentUserRole)} | Таблица: {currentTableName} | Ничего не найдено";
                    }
                    filterForm.Close();
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Ошибка фильтрации: {ex.Message}", "Ошибка",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };

            filterForm.Controls.Add(columnBox);
            filterForm.Controls.Add(operatorBox);
            filterForm.Controls.Add(valueBox);
            filterForm.Controls.Add(btnApply);

            filterForm.ShowDialog();
        }

        private void DataGrid_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (dataGrid.Rows[e.RowIndex].Cells[e.ColumnIndex] is DataGridViewTextBoxCell cell)
            {
                cell.Style.WrapMode = DataGridViewTriState.True;
            }
        }

        // ========== СПЕЦИАЛЬНЫЙ МЕТОД ДЛЯ ПРОДЛЕНИЯ КНИГИ ==========

        private void ExtendBookLoan()
        {
            if (dataGrid.CurrentRow == null)
            {
                MessageBox.Show("Выберите запись о выдаче книги для продления.", "Информация",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            try
            {
                DataGridViewRow selectedRow = dataGrid.CurrentRow;

                // Проверяем, что запись принадлежит текущему читателю
                object readerIdCell = selectedRow.Cells["Читатель"]?.Value;
                if (readerIdCell == null)
                {
                    // Пробуем найти поле с другим именем
                    foreach (DataGridViewCell cell in selectedRow.Cells)
                    {
                        if (cell.OwningColumn.HeaderText.ToLower().Contains("читатель"))
                        {
                            readerIdCell = cell.Value;
                            break;
                        }
                    }
                }

                if (readerIdCell?.ToString() != currentUserLogin)
                {
                    MessageBox.Show("Вы можете продлевать только свои книги.", "Ошибка",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                // Получаем текущую дату возврата
                object returnDateCell = selectedRow.Cells["ДатаВозврата"]?.Value;
                if (returnDateCell == null)
                {
                    // Пробуем найти поле с другим именем
                    foreach (DataGridViewCell cell in selectedRow.Cells)
                    {
                        if (cell.OwningColumn.HeaderText.ToLower().Contains("дата") &&
                            cell.OwningColumn.HeaderText.ToLower().Contains("возврат"))
                        {
                            returnDateCell = cell.Value;
                            break;
                        }
                    }
                }

                if (!DateTime.TryParse(returnDateCell?.ToString(), out DateTime returnDate))
                {
                    MessageBox.Show("Не удалось определить дату возврата.", "Ошибка",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                // Предлагаем новую дату (например, +14 дней)
                DateTime newReturnDate = returnDate.AddDays(14);

                using (var extendForm = new Form())
                {
                    extendForm.Text = "Продление книги";
                    extendForm.Size = new Size(400, 250);
                    extendForm.StartPosition = FormStartPosition.CenterParent;

                    Label lblCurrent = new Label
                    {
                        Text = $"Текущая дата возврата: {returnDate:dd.MM.yyyy}",
                        Location = new Point(20, 20),
                        Size = new Size(350, 30),
                        Font = new Font("Segoe UI", 10, FontStyle.Bold)
                    };

                    Label lblNew = new Label
                    {
                        Text = "Новая дата возврата:",
                        Location = new Point(20, 60),
                        Size = new Size(150, 25)
                    };

                    DateTimePicker datePicker = new DateTimePicker
                    {
                        Location = new Point(180, 60),
                        Size = new Size(150, 25),
                        Value = newReturnDate,
                        MinDate = DateTime.Today,
                        Format = DateTimePickerFormat.Short
                    };

                    Button btnExtend = new Button
                    {
                        Text = "↷ Продлить",
                        Location = new Point(100, 120),
                        Size = new Size(100, 35),
                        BackColor = Color.FromArgb(23, 162, 184),
                        ForeColor = Color.White,
                        Font = new Font("Segoe UI", 10, FontStyle.Bold)
                    };

                    Button btnCancel = new Button
                    {
                        Text = "❌ Отмена",
                        Location = new Point(220, 120),
                        Size = new Size(100, 35),
                        BackColor = Color.FromArgb(108, 117, 125),
                        ForeColor = Color.White
                    };

                    btnExtend.Click += (s, e) =>
                    {
                        using (var conn = new NpgsqlConnection(connectionString))
                        {
                            conn.Open();

                            // Получаем ID записи (ищем поле с ID)
                            string recordId = "";
                            foreach (DataGridViewCell cell in selectedRow.Cells)
                            {
                                if (cell.OwningColumn.HeaderText.ToUpper().Contains("ID"))
                                {
                                    recordId = cell.Value?.ToString();
                                    break;
                                }
                            }

                            if (!string.IsNullOrEmpty(recordId))
                            {
                                // Обновляем по ID
                                string updateSql = $@"UPDATE ""Выдача/возврат книги"" 
                                                   SET ""ДатаВозврата"" = '{datePicker.Value:yyyy-MM-dd}' 
                                                   WHERE ""ID"" = {recordId}";

                                var cmd = new NpgsqlCommand(updateSql, conn);
                                int rowsAffected = cmd.ExecuteNonQuery();

                                MessageBox.Show($"Книга успешно продлена до {datePicker.Value:dd.MM.yyyy}", "Успех",
                                    MessageBoxButtons.OK, MessageBoxIcon.Information);

                                extendForm.Close();
                                RefreshCurrentTable();
                            }
                            else
                            {
                                MessageBox.Show("Не удалось идентифицировать запись для обновления.", "Ошибка",
                                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                            }
                        }
                    };

                    btnCancel.Click += (s, e) => extendForm.Close();

                    extendForm.Controls.AddRange(new Control[] { lblCurrent, lblNew, datePicker, btnExtend, btnCancel });
                    extendForm.ShowDialog();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка при продлении книги: {ex.Message}", "Ошибка",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}