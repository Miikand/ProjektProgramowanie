using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using MySqlConnector;
using System.Linq;
using System.Text;

namespace Gra_RPG
{
    // === KLASY ===

    // Klasa przechowująca postęp użytkownika (poziom i doświadczenie)
    public class UserProgress
    {
        public int Level { get; set; } = 1;
        public int Experience { get; set; } = 0;

        public void LevelUp()
        {
            Level++;
            Experience = 0; // Resetujemy doświadczenie po awansie na wyższy poziom
        }
    }

    // Klasa reprezentująca użytkownika
    public class User
    {
        public string Username { get; set; }
        public string Password { get; set; }
        public UserProgress Progress { get; set; }

        public User(string username, string password)
        {
            Username = username;
            Password = password;
            Progress = new UserProgress();
        }
    }

    // Klasa zarządzająca użytkownikami, logowaniem i rejestracją
    public class UserManager
    {
        private List<User> users;

        // Hasło użytkownika MariaDB (w razie potrzeby zmień port na 3305 lub 3306).
        private const string ConnectionString =
            "Server=localhost;Port=3306;Database=gra_rpg;User ID=root;Password=123;";

        public UserManager()
        {
            users = new List<User>();
        }

        public void RegisterUser()
        {
            Console.Write("\nPodaj nazwę użytkownika: ");
            string username = Console.ReadLine()?.Trim();

            if (string.IsNullOrWhiteSpace(username))
            {
                Console.WriteLine("\n>>> Nazwa użytkownika nie może być pusta! <<<\n");
                return;
            }

            Console.Write("Podaj hasło: ");
            string password = Console.ReadLine()?.Trim();

            if (string.IsNullOrWhiteSpace(password))
            {
                Console.WriteLine("\n>>> Hasło nie może być puste! <<<\n");
                return;
            }

            try
            {
                using (var connection = new MySqlConnection(ConnectionString))
                {
                    connection.Open();

                    using (var command = new MySqlCommand(
                        "INSERT INTO users (username, password, level, experience) VALUES (@username, @password, @level, @experience)",
                        connection))
                    {
                        command.Parameters.AddWithValue("@username", username);
                        command.Parameters.AddWithValue("@password", password);
                        command.Parameters.AddWithValue("@level", 1);
                        command.Parameters.AddWithValue("@experience", 0);
                        command.ExecuteNonQuery();
                    }
                }

                users.Add(new User(username, password));
                Console.WriteLine("\n>>> Rejestracja zakończona sukcesem! <<<\n");
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                Console.WriteLine("\n>>> Użytkownik o takiej nazwie już istnieje! <<<\n");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"\n>>> Błąd rejestracji: {ex.Message} <<<\n");
            }
        }

        public User LoginUser()
        {
            Console.Write("\nPodaj nazwę użytkownika: ");
            string username = Console.ReadLine()?.Trim();
            Console.Write("Podaj hasło: ");
            string password = Console.ReadLine()?.Trim();

            try
            {
                using (var connection = new MySqlConnection(ConnectionString))
                {
                    connection.Open();

                    using (var command = new MySqlCommand(
                        "SELECT username, password, level, experience FROM users WHERE username = @username LIMIT 1",
                        connection))
                    {
                        command.Parameters.AddWithValue("@username", username);

                        using (var reader = command.ExecuteReader())
                        {
                            if (!reader.Read())
                            {
                                Console.WriteLine("\n>>> Nie znaleziono użytkownika o podanej nazwie. <<<\n");
                                return null;
                            }

                            string savedPassword = reader.GetString("password");

                            if (savedPassword != password)
                            {
                                Console.WriteLine("\n>>> Nieprawidłowe hasło. <<<\n");
                                return null;
                            }

                            User user = new User(
                                reader.GetString("username"),
                                savedPassword)
                            {
                                Progress = new UserProgress
                                {
                                    Level = reader.GetInt32("level"),
                                    Experience = reader.GetInt32("experience")
                                }
                            };

                            var existing = users.FirstOrDefault(u => u.Username == user.Username);
                            if (existing != null)
                            {
                                existing.Progress.Level = user.Progress.Level;
                                existing.Progress.Experience = user.Progress.Experience;
                            }
                            else
                            {
                                users.Add(user);
                            }

                            return user;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"\n>>> Błąd logowania: {ex.Message} <<<\n");
                return null;
            }
        }

        // Zapisuje postać oraz cały jej ekwipunek.
        public void SaveCharacter(User user, Character player)
        {
            if (user == null || player == null) return;

            user.Progress.Level = player.Level;
            user.Progress.Experience = player.Experience;

            try
            {
                using (var connection = new MySqlConnection(ConnectionString))
                {
                    connection.Open();
                    using (var transaction = connection.BeginTransaction())
                    {
                        int userId;
                        using (var userCommand = new MySqlCommand(
                            "SELECT id FROM users WHERE username = @username",
                            connection, transaction))
                        {
                            userCommand.Parameters.AddWithValue("@username", user.Username);
                            object result = userCommand.ExecuteScalar();
                            if (result == null || result == DBNull.Value)
                                throw new Exception("Nie znaleziono użytkownika w bazie.");
                            userId = Convert.ToInt32(result);
                        }

                        using (var characterCommand = new MySqlCommand(
                            @"INSERT INTO characters
                                (user_id, character_name, character_class, level, experience, hp, max_hp, attack_power)
                              VALUES
                                (@userId, @name, @class, @level, @experience, @hp, @maxHp, @attackPower)
                              ON DUPLICATE KEY UPDATE
                                character_name = VALUES(character_name),
                                character_class = VALUES(character_class),
                                level = VALUES(level),
                                experience = VALUES(experience),
                                hp = VALUES(hp),
                                max_hp = VALUES(max_hp),
                                attack_power = VALUES(attack_power)",
                            connection, transaction))
                        {
                            characterCommand.Parameters.AddWithValue("@userId", userId);
                            characterCommand.Parameters.AddWithValue("@name", player.Name);
                            characterCommand.Parameters.AddWithValue("@class", player.Class);
                            characterCommand.Parameters.AddWithValue("@level", player.Level);
                            characterCommand.Parameters.AddWithValue("@experience", player.Experience);
                            characterCommand.Parameters.AddWithValue("@hp", player.HP);
                            characterCommand.Parameters.AddWithValue("@maxHp", player.MaxHP);
                            characterCommand.Parameters.AddWithValue("@attackPower", player.AttackPower);
                            characterCommand.ExecuteNonQuery();
                        }

                        int characterId;
                        using (var idCommand = new MySqlCommand(
                            "SELECT id FROM characters WHERE user_id = @userId",
                            connection, transaction))
                        {
                            idCommand.Parameters.AddWithValue("@userId", userId);
                            characterId = Convert.ToInt32(idCommand.ExecuteScalar());
                        }

                        using (var deleteCommand = new MySqlCommand(
                            "DELETE FROM inventory_items WHERE character_id = @characterId",
                            connection, transaction))
                        {
                            deleteCommand.Parameters.AddWithValue("@characterId", characterId);
                            deleteCommand.ExecuteNonQuery();
                        }

                        for (int i = 0; i < player.Inventory.Count; i++)
                        {
                            Item item = player.Inventory[i];
                            using (var itemCommand = new MySqlCommand(
                                @"INSERT INTO inventory_items
                                    (character_id, item_name, description, power, item_type, sort_order)
                                  VALUES
                                    (@characterId, @name, @description, @power, @type, @sortOrder)",
                                connection, transaction))
                            {
                                itemCommand.Parameters.AddWithValue("@characterId", characterId);
                                itemCommand.Parameters.AddWithValue("@name", item.Name);
                                itemCommand.Parameters.AddWithValue("@description", item.Description);
                                itemCommand.Parameters.AddWithValue("@power", item.Power);
                                itemCommand.Parameters.AddWithValue("@type", (int)item.Type);
                                itemCommand.Parameters.AddWithValue("@sortOrder", i);
                                itemCommand.ExecuteNonQuery();
                            }
                        }

                        using (var progressCommand = new MySqlCommand(
                            "UPDATE users SET level = @level, experience = @experience WHERE id = @userId",
                            connection, transaction))
                        {
                            progressCommand.Parameters.AddWithValue("@level", player.Level);
                            progressCommand.Parameters.AddWithValue("@experience", player.Experience);
                            progressCommand.Parameters.AddWithValue("@userId", userId);
                            progressCommand.ExecuteNonQuery();
                        }

                        transaction.Commit();
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"\n>>> Błąd zapisywania postaci: {ex.Message} <<<\n");
            }
        }

        // Wczytuje zapisaną postać i jej ekwipunek. Zwraca null, jeśli gracz nie ma jeszcze postaci.
        public Character LoadCharacter(User user)
        {
            if (user == null) return null;

            try
            {
                using (var connection = new MySqlConnection(ConnectionString))
                {
                    connection.Open();

                    int characterId;
                    string characterName;
                    string characterClass;
                    int level, experience, hp, maxHp, attackPower;

                    using (var command = new MySqlCommand(
                        @"SELECT c.id, c.character_name, c.character_class, c.level,
                                 c.experience, c.hp, c.max_hp, c.attack_power
                          FROM characters c
                          INNER JOIN users u ON u.id = c.user_id
                          WHERE u.username = @username
                          LIMIT 1",
                        connection))
                    {
                        command.Parameters.AddWithValue("@username", user.Username);
                        using (var reader = command.ExecuteReader())
                        {
                            if (!reader.Read()) return null;

                            characterId = reader.GetInt32("id");
                            characterName = reader.GetString("character_name");
                            characterClass = reader.GetString("character_class");
                            level = reader.GetInt32("level");
                            experience = reader.GetInt32("experience");
                            hp = reader.GetInt32("hp");
                            maxHp = reader.GetInt32("max_hp");
                            attackPower = reader.GetInt32("attack_power");
                        }
                    }

                    Character player;
                    switch (characterClass.ToLower())
                    {
                        case "mag":
                            player = new Mage(characterName);
                            break;
                        case "łucznik":
                        case "lucznik":
                            player = new Archer(characterName);
                            break;
                        case "wojownik":
                            player = new Warrior(characterName);
                            break;
                        default:
                            throw new Exception("Nieznana klasa zapisanej postaci: " + characterClass);
                    }

                    player.RestoreSavedStats(level, experience, hp, maxHp, attackPower);

                    using (var itemCommand = new MySqlCommand(
                        @"SELECT item_name, description, power, item_type
                          FROM inventory_items
                          WHERE character_id = @characterId
                          ORDER BY sort_order, id",
                        connection))
                    {
                        itemCommand.Parameters.AddWithValue("@characterId", characterId);
                        using (var reader = itemCommand.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                var item = new Item(
                                    reader.GetString("item_name"),
                                    reader.GetString("description"),
                                    reader.GetInt32("power"),
                                    (ItemType)reader.GetInt32("item_type"));
                                player.AddItem(item);
                            }
                        }
                    }

                    return player;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"\n>>> Błąd wczytywania postaci: {ex.Message} <<<\n");
                return null;
            }
        }

        public void SaveUsers()
        {
            try
            {
                using (var connection = new MySqlConnection(ConnectionString))
                {
                    connection.Open();

                    foreach (var user in users)
                    {
                        using (var command = new MySqlCommand(
                            "UPDATE users SET level = @level, experience = @experience WHERE username = @username",
                            connection))
                        {
                            command.Parameters.AddWithValue("@username", user.Username);
                            command.Parameters.AddWithValue("@level", user.Progress.Level);
                            command.Parameters.AddWithValue("@experience", user.Progress.Experience);
                            command.ExecuteNonQuery();
                        }
                    }
                }

                Console.WriteLine("\n>>> Dane użytkowników zapisano w MariaDB. <<<\n");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"\n>>> Błąd zapisywania danych: {ex.Message} <<<\n");
            }
        }

        public void LoadUsers()
        {
            try
            {
                using (var connection = new MySqlConnection(ConnectionString))
                {
                    connection.Open();

                    using (var createCommand = new MySqlCommand(
                        @"CREATE TABLE IF NOT EXISTS users (
                            id INT NOT NULL AUTO_INCREMENT PRIMARY KEY,
                            username VARCHAR(100) NOT NULL UNIQUE,
                            password TEXT NOT NULL,
                            level INT NOT NULL DEFAULT 1,
                            experience INT NOT NULL DEFAULT 0
                        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4",
                        connection))
                    {
                        createCommand.ExecuteNonQuery();
                    }

                    using (var characterTableCommand = new MySqlCommand(
                        @"CREATE TABLE IF NOT EXISTS characters (
                            id INT NOT NULL AUTO_INCREMENT PRIMARY KEY,
                            user_id INT NOT NULL UNIQUE,
                            character_name VARCHAR(100) NOT NULL,
                            character_class VARCHAR(50) NOT NULL,
                            level INT NOT NULL DEFAULT 1,
                            experience INT NOT NULL DEFAULT 0,
                            hp INT NOT NULL,
                            max_hp INT NOT NULL,
                            attack_power INT NOT NULL,
                            CONSTRAINT fk_characters_users
                                FOREIGN KEY (user_id) REFERENCES users(id) ON DELETE CASCADE
                          ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4",
                        connection))
                    {
                        characterTableCommand.ExecuteNonQuery();
                    }

                    using (var inventoryTableCommand = new MySqlCommand(
                        @"CREATE TABLE IF NOT EXISTS inventory_items (
                            id INT NOT NULL AUTO_INCREMENT PRIMARY KEY,
                            character_id INT NOT NULL,
                            item_name VARCHAR(150) NOT NULL,
                            description TEXT NOT NULL,
                            power INT NOT NULL,
                            item_type INT NOT NULL,
                            sort_order INT NOT NULL DEFAULT 0,
                            CONSTRAINT fk_inventory_characters
                                FOREIGN KEY (character_id) REFERENCES characters(id) ON DELETE CASCADE
                          ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4",
                        connection))
                    {
                        inventoryTableCommand.ExecuteNonQuery();
                    }

                    users.Clear();

                    using (var command = new MySqlCommand(
                        "SELECT username, password, level, experience FROM users ORDER BY id",
                        connection))
                    using (var reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            var user = new User(
                                reader.GetString("username"),
                                reader.GetString("password"))
                            {
                                Progress = new UserProgress
                                {
                                    Level = reader.GetInt32("level"),
                                    Experience = reader.GetInt32("experience")
                                }
                            };

                            users.Add(user);
                        }
                    }
                }

                Console.WriteLine("\n>>> Dane użytkowników wczytano z MariaDB. <<<\n");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"\n>>> Błąd wczytywania danych z MariaDB: {ex.Message} <<<\n");
            }
        }
    }

    // Klasa reprezentująca przedmiot
    public class Item
    {
        public string Name { get; set; }
        public string Description { get; set; }
        public int Power { get; set; }
        public ItemType Type { get; set; }

        public Item(string name, string description, int power, ItemType type)
        {
            Name = name;
            Description = description;
            Power = power;
            Type = type;
        }
    }

    // Typy przedmiotów
    public enum ItemType
    {
        Weapon,
        HealthPotion
    }

    // Klasa bazowa dla postaci i przeciwników
    public abstract class Entity
    {
        public string Name { get; set; }
        public int Level { get; protected set; }
        public int HP { get; protected set; }
        public int MaxHP { get; protected set; }
        public int AttackPower { get; protected set; }
        public List<Item> Inventory { get; private set; }

        public Entity(string name, int level, int maxHP, int attackPower)
        {
            Name = name;
            Level = level;
            MaxHP = maxHP;
            HP = maxHP;
            AttackPower = attackPower;
            Inventory = new List<Item>();
        }

        public void TakeDamage(int damage)
        {
            HP -= damage;
            if (HP < 0) HP = 0;
        }

        public bool IsDefeated()
        {
            return HP <= 0;
        }

        public void AddItem(Item item)
        {
            Inventory.Add(item);
        }

        public void DisplayInventory()
        {
            Console.WriteLine($"\n=== Ekwipunek {Name} ===");
            if (Inventory.Count == 0)
            {
                Console.WriteLine("Brak przedmiotów w ekwipunku.");
                return;
            }

            for (int i = 0; i < Inventory.Count; i++)
            {
                var item = Inventory[i];
                Console.WriteLine($"{i + 1}. {item.Name} - {item.Description} (Moc: {item.Power})");
            }
        }

        public void UseItem(int index)
        {
            if (index < 0 || index >= Inventory.Count)
            {
                Console.WriteLine("\n>>> Nieprawidłowy wybór. <<<");
                return;
            }

            Item item = Inventory[index];
            if (item.Type == ItemType.HealthPotion)
            {
                HP = Math.Min(MaxHP, HP + item.Power);
                Console.WriteLine($"\n>>> Użyto {item.Name}. Odzyskano {item.Power} HP. Aktualne HP: {HP}/{MaxHP} <<<\n");
                Inventory.RemoveAt(index);
            }
            else if (item.Type == ItemType.Weapon)
            {
                Console.WriteLine($"\n>>> Użyto {item.Name}. Atak zwiększony o {item.Power}. <<<");
                AttackPower += item.Power;
                Inventory.RemoveAt(index); // Usuń przedmiot po użyciu
            }
        }

        // Polimorficzna metoda specjalna zdolności
        public virtual void SpecialAbility()
        {
            Console.WriteLine($"{Name} używa podstawowej zdolności.");
        }
    }

    // Klasa reprezentująca postać gracza
    public class Character : Entity
    {
        public string Class { get; set; }
        public int Experience { get; set; }

        public Character(string name, string charClass, int startLevel = 1, int startExperience = 0)
            : base(name, startLevel, 100, 10)
        {
            Class = charClass;
            Experience = startExperience;

            switch (Class.ToLower())
            {
                case "mag":
                    MaxHP = 80;
                    AttackPower = 20;
                    break;
                case "łucznik":
                    MaxHP = 100;
                    AttackPower = 15;
                    break;
                case "wojownik":
                    MaxHP = 120;
                    AttackPower = 10;
                    break;
                default:
                    throw new ArgumentException("Nieznana klasa postaci");
            }

            HP = MaxHP;
        }

        // Przywraca statystyki postaci odczytane z bazy danych.
        public void RestoreSavedStats(int level, int experience, int hp, int maxHp, int attackPower)
        {
            Level = level;
            Experience = experience;
            MaxHP = maxHp;
            HP = Math.Min(hp, maxHp);
            AttackPower = attackPower;
        }

        public void GainExperience(int experiencePoints)
        {
            Experience += experiencePoints;

            // Sprawdzamy, czy doświadczenie przekroczyło 100, co powoduje awans na poziom
            while (Experience >= 100)
            {
                Experience -= 100; // Zmniejszamy doświadczenie o 100
                Level++; // Zwiększamy poziom postaci

                // Zwiększenie HP i obrażeń o 1% na każdym poziomie
                MaxHP = (int)(MaxHP * 1.01);
                AttackPower = (int)(AttackPower * 1.01);

                // Wyświetlamy informację o awansie
                Console.WriteLine($"\n>>> {Name} osiągnął nowy poziom! Poziom: {Level} <<<");
                Console.WriteLine($">>> Maksymalne HP: {MaxHP}, Moc ataku: {AttackPower} <<<");
            }
        }
    }

    // Polimorficzne podklasy dla postaci gracza
    public class Mage : Character
    {
        public Mage(string name, int level = 1, int exp = 0) : base(name, "mag", level, exp) { }
        public override void SpecialAbility() => Console.WriteLine($"{Name} rzuca potężny czar obszarowy!");
    }

    public class Archer : Character
    {
        public Archer(string name, int level = 1, int exp = 0) : base(name, "łucznik", level, exp) { }
        public override void SpecialAbility() => Console.WriteLine($"{Name} wypuszcza deszcz strzał!");
    }

    public class Warrior : Character
    {
        public Warrior(string name, int level = 1, int exp = 0) : base(name, "wojownik", level, exp) { }
        public override void SpecialAbility() => Console.WriteLine($"{Name} wykonuje potężne uderzenie tarczą!");
    }

    // Klasa reprezentująca przeciwnika
    public class Enemy : Entity
    {
        protected static Random random = new Random();

        // Słownik ataków dla przeciwników
        protected Dictionary<string, (int minDamage, int maxDamage)> attackTypes;

        public Enemy(string name, int level, int maxHP, int attackPower)
            : base(name, level, maxHP, attackPower)
        {
            attackTypes = new Dictionary<string, (int, int)>();
        }

        // Skalowanie statystyk przeciwnika na podstawie poziomu
        public void ScaleStats()
        {
            MaxHP = (int)(MaxHP * (1 + 0.01 * Level)); // HP rośnie o 1% na poziom
            AttackPower = (int)(AttackPower * (1 + 0.01 * Level)); // Obrażenia rosną o 1% na poziom
        }

        // Przypisanie ataków do przeciwnika
        public void SetAttacks(List<(string, int, int)> attacks)
        {
            attackTypes.Clear();
            foreach (var attack in attacks)
            {
                attackTypes.Add(attack.Item1, (attack.Item2, attack.Item3));
            }
        }

        // Polimorficzny wybór losowego ataku przeciwnika
        public virtual string GetRandomAttack(out int damage)
        {
            if (attackTypes.Count == 0)
            {
                damage = 5;
                return "Zwykły cios";
            }
            var attack = attackTypes.ElementAt(random.Next(attackTypes.Count));
            damage = random.Next(attack.Value.minDamage, attack.Value.maxDamage + 1);
            return attack.Key;
        }
    }

    // Polimorficzne klasy przeciwników
    public class Goblin : Enemy
    {
        public Goblin() : base("Goblin", 1, 50, 10)
        {
            SetAttacks(new List<(string, int, int)> { ("Sztylet", 5, 12), ("Skradzione życie", 2, 6) });
        }
        public override string GetRandomAttack(out int damage)
        {
            string atk = base.GetRandomAttack(out damage);
            damage += 2; // Goblin zadaje bonusowe obrażenia z zaskoczenia
            return atk + " (Chytry atak)";
        }
    }

    public class Dragon : Enemy
    {
        public Dragon() : base("Smok", 3, 150, 30)
        {
            SetAttacks(new List<(string, int, int)> { ("Ognisty podmuch", 20, 40), ("Skrzydła", 10, 30) });
        }
        public override void SpecialAbility() => Console.WriteLine($"{Name} zieje potężnym ogniem na całą planszę!");
    }

    // Klasa odpowiedzialna za wyświetlanie menu
    public class Menu
    {
        public void ShowTutorial()
        {
            Console.WriteLine("\n=== Tutorial dla nowego gracza ===");
            Console.WriteLine("Witaj w grze RPG!");
            Console.WriteLine("Twoim celem jest walka z potworami, zdobywanie doświadczenia i przedmiotów.");
            Console.WriteLine("Oto kilka ważnych informacji:");
            Console.WriteLine("1. Walczysz, aby zdobywać doświadczenie i podnosić poziom postaci.");
            Console.WriteLine("2. W ekwipunku znajdziesz mikstury zdrowia i broń, które pomogą Ci w walce.");
            Console.WriteLine("3. Pamiętaj, aby zarządzać ekwipunkiem i używać przedmiotów w odpowiednich momentach.");
            Console.WriteLine("4. Po wygranej walce możesz zdobyć nagrody, takie jak nowe przedmioty.");
            Console.WriteLine("\nPowodzenia w grze! Rozpocznij swoją przygodę!");
            Console.WriteLine("\nNaciśnij dowolny klawisz, aby kontynuować...");
            Console.ReadKey();
        }

        public void ShowAuthMenu()
        {
            Console.WriteLine("\n=== Menu Logowania ===");
            Console.WriteLine("1. Zarejestruj użytkownika");
            Console.WriteLine("2. Zaloguj się");
            Console.WriteLine("3. Wyjdź");
            Console.Write("Wybierz opcję: ");
        }

        public void ShowMainMenu()
        {
            Console.WriteLine("\n=== Główne Menu ===");
            Console.WriteLine("1. Rozpocznij bitwę");
            Console.WriteLine("2. Zarządzaj ekwipunkiem");
            Console.WriteLine("3. Wyloguj się");
            Console.WriteLine("4. Wyjdź z gry");
            Console.Write("Wybierz opcję: ");
        }

        public void ShowInventoryMenu(Character player)
        {
            Console.WriteLine("\n=== Ekwipunek ===");
            player.DisplayInventory();
            Console.WriteLine("\nWybierz przedmiot do użycia lub naciśnij '0' aby wrócić:");
            string choice = Console.ReadLine()?.Trim();

            if (int.TryParse(choice, out int itemIndex) && itemIndex > 0 && itemIndex <= player.Inventory.Count)
            {
                player.UseItem(itemIndex - 1);
            }
            else if (choice == "0")
            {
                return;
            }
            else
            {
                Console.WriteLine("\n>>> Nieprawidłowy wybór. <<<");
            }
        }

        public Character CreateCharacter(int startLevel = 1, int startExperience = 0)
        {
            Console.WriteLine("\n=== Tworzenie Postaci ===");
            Console.Write("Podaj nazwę postaci: ");
            string name = Console.ReadLine()?.Trim();

            Console.WriteLine("Wybierz klasę postaci:");
            Console.WriteLine("1. Mag");
            Console.WriteLine("2. Łucznik");
            Console.WriteLine("3. Wojownik");
            Console.Write("Wybierz opcję: ");

            string classChoice = Console.ReadLine()?.Trim();

            Character newCharacter = classChoice switch
            {
                "1" => new Mage(name, startLevel, startExperience),
                "2" => new Archer(name, startLevel, startExperience),
                "3" => new Warrior(name, startLevel, startExperience),
                _ => throw new ArgumentException("Nieprawidłowy wybór klasy postaci")
            };

            Console.WriteLine($"\n>>> Utworzono postać: {name}, Klasa: {newCharacter.Class} <<<\n");
            return newCharacter;
        }
    }

    // Klasa odpowiedzialna za przeprowadzanie walki
    public class Game
    {
        private Random random = new Random();

        public void StartBattle(Character player, Enemy enemy)
        {
            Console.WriteLine("\n=== Rozpoczęcie walki ===");

            player.SpecialAbility();
            enemy.SpecialAbility();

            if (enemy.Name == "Ork")
            {
                enemy.SetAttacks(new List<(string, int, int)> { ("Młot", 8, 15), ("Rage", 10, 20) });
            }
            else if (enemy.Name == "Wampir")
            {
                enemy.SetAttacks(new List<(string, int, int)> { ("Ukąszenie", 15, 25), ("Czarny Mrok", 10, 20) });
            }
            else if (enemy.Name == "Szkielet")
            {
                enemy.SetAttacks(new List<(string, int, int)> { ("Strzał z łuku", 17, 27), ("Cios mieczem", 12, 22) });
            }
            else if (enemy.Name == "Zombiak")
            {
                enemy.SetAttacks(new List<(string, int, int)> { ("Uderzenie", 19, 29), ("Zarażenie", 15, 25) });
            }
            else if (enemy.Name == "Czarodziej")
            {
                enemy.SetAttacks(new List<(string, int, int)> { ("Kula Ognia", 21, 31), ("Zamrożenie", 17, 27) });
            }
            else if (enemy.Name == "Minotaur")
            {
                enemy.SetAttacks(new List<(string, int, int)> { ("Rogaty atak", 23, 33), ("Szalony bieg", 19, 30) });
            }
            else if (enemy.Name == "Demon")
            {
                enemy.SetAttacks(new List<(string, int, int)> { ("Ognisty wybuch", 28, 40), ("Cios piekielny", 30, 35) });
            }

            enemy.ScaleStats(); // Skalowanie statystyk przeciwnika przed każdą walką

            while (!player.IsDefeated() && !enemy.IsDefeated())
            {
                Console.WriteLine($"\n{player.Name}: {player.HP}/{player.MaxHP} HP");
                Console.WriteLine($"{enemy.Name}: {enemy.HP}/{enemy.MaxHP} HP");
                Console.WriteLine("\n1. Atakuj");
                Console.WriteLine("2. Użyj przedmiotu");
                Console.Write("Wybierz akcję: ");

                string action = Console.ReadLine()?.Trim();
                int damage;

                switch (action)
                {
                    case "1":
                        int playerDamage = random.Next(Math.Max(1, player.AttackPower - 5), player.AttackPower + 5);
                        enemy.TakeDamage(playerDamage);
                        Console.WriteLine($"\n>>> Zadałeś {playerDamage} obrażeń przeciwnikowi! <<<");
                        break;
                    case "2":
                        player.DisplayInventory();
                        Console.Write("Wybierz przedmiot do użycia (numer): ");
                        if (int.TryParse(Console.ReadLine(), out int itemIndex))
                        {
                            player.UseItem(itemIndex - 1);
                        }
                        else
                        {
                            Console.WriteLine("\n>>> Nieprawidłowy wybór. <<<");
                        }
                        break;
                    default:
                        Console.WriteLine("\n>>> Nieprawidłowy wybór. <<<");
                        break;
                }

                if (!enemy.IsDefeated())
                {
                    string enemyAttack = enemy.GetRandomAttack(out damage);
                    player.TakeDamage(damage);
                    Console.WriteLine($"\n>>> {enemy.Name} użył ataku: {enemyAttack} i zadał {damage} obrażeń! <<<");
                }
            }

            if (player.IsDefeated())
            {
                Console.WriteLine("\n>>> Zostałeś pokonany. <<<");
            }
            else
            {
                Console.WriteLine("\n>>> Pokonałeś przeciwnika! <<<");
                player.GainExperience(50); // Dodawanie doświadczenia po wygranej walce
            }
        }

        public void RewardPlayer(Character player)
        {
            Console.WriteLine("\n=== Łupy po walce ===");

            // 75% szans na miksturę
            if (random.Next(100) < 75)
            {
                Item potion = new Item("Mikstura Zdrowia", "Przywraca 50 HP.", 50, ItemType.HealthPotion);
                player.AddItem(potion);
                Console.WriteLine($">>> Otrzymano: {potion.Name} - {potion.Description}");
            }

            // 20% szans na nową broń
            if (random.Next(100) < 20)
            {
                Item weapon = new Item("Miecz", "Zwiększa moc ataku.", 10, ItemType.Weapon);
                player.AddItem(weapon);
                Console.WriteLine($">>> Otrzymano: {weapon.Name} - {weapon.Description}");
            }
        }
    }

    // Klasa główna gry
    class Program
    {
        static void Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.InputEncoding = Encoding.UTF8;

            UserManager userManager = new UserManager();
            userManager.LoadUsers();
            Menu menu = new Menu();
            User currentUser = null;
            Character player = null;
            bool loggedIn = false;
            bool exit = false;

            while (!exit)
            {
                if (!loggedIn)
                {
                    menu.ShowAuthMenu();
                    string choice = Console.ReadLine()?.Trim();

                    switch (choice)
                    {
                        case "1":
                            userManager.RegisterUser();
                            break;
                        case "2":
                            currentUser = userManager.LoginUser();
                            if (currentUser != null)
                            {
                                loggedIn = true;
                                Console.WriteLine($"\n>>> Zalogowano jako: {currentUser.Username} <<<\n");
                                player = userManager.LoadCharacter(currentUser);
                                if (player != null)
                                {
                                    Console.WriteLine($"\n>>> Wczytano postać: {player.Name} | Poziom: {player.Level} | EXP: {player.Experience} <<<\n");
                                }
                                else
                                {
                                    player = menu.CreateCharacter(currentUser.Progress.Level, currentUser.Progress.Experience);
                                    userManager.SaveCharacter(currentUser, player);
                                    menu.ShowTutorial(); // Tutorial tylko po utworzeniu nowej postaci
                                }
                            }
                            break;
                        case "3":
                            exit = true;
                            break;
                        default:
                            Console.WriteLine("\n>>> Nieprawidłowy wybór. <<<");
                            break;
                    }
                }
                else
                {
                    menu.ShowMainMenu();
                    string choice = Console.ReadLine()?.Trim();

                    switch (choice)
                    {
                        case "1":
                            Enemy enemy1 = new Goblin();
                            var enemy2 = new Enemy("Ork", 2, 70, 15);
                            Enemy enemy3 = new Dragon();
                            var enemy4 = new Enemy("Wampir", 4, 80, 20);
                            var enemy5 = new Enemy("Szkielet", 5, 90, 25);
                            var enemy6 = new Enemy("Zombiak", 6, 95, 27);
                            var enemy7 = new Enemy("Czarodziej", 7, 100, 30);
                            var enemy8 = new Enemy("Minotaur", 5, 105, 33);
                            var enemy9 = new Enemy("Demon", 3, 300, 35);

                            Console.WriteLine("Wybierz przeciwnika do walki:");
                            Console.WriteLine("1. Goblin");
                            Console.WriteLine("2. Ork");
                            Console.WriteLine("3. Smok");
                            Console.WriteLine("4. Wampir");
                            Console.WriteLine("5. Szkielet");
                            Console.WriteLine("6. Zombiak");
                            Console.WriteLine("7. Czarodziej");
                            Console.WriteLine("8. Minotaur");
                            Console.WriteLine("9. Demon");
                            Console.Write("Wybierz opcję: ");
                            string enemyChoice = Console.ReadLine()?.Trim();
                            Enemy selectedEnemy = null;

                            switch (enemyChoice)
                            {
                                case "1":
                                    selectedEnemy = enemy1;
                                    break;
                                case "2":
                                    selectedEnemy = enemy2;
                                    break;
                                case "3":
                                    selectedEnemy = enemy3;
                                    break;
                                case "4":
                                    selectedEnemy = enemy4;
                                    break;
                                case "5":
                                    selectedEnemy = enemy5;
                                    break;
                                case "6":
                                    selectedEnemy = enemy6;
                                    break;
                                case "7":
                                    selectedEnemy = enemy7;
                                    break;
                                case "8":
                                    selectedEnemy = enemy8;
                                    break;
                                case "9":
                                    selectedEnemy = enemy9;
                                    break;
                                default:
                                    Console.WriteLine("\n>>> Nieprawidłowy wybór. <<<");
                                    continue;
                            }

                            var game = new Game();
                            game.StartBattle(player, selectedEnemy);
                            game.RewardPlayer(player);
                            userManager.SaveCharacter(currentUser, player);
                            break;
                        case "2":
                            menu.ShowInventoryMenu(player);
                            userManager.SaveCharacter(currentUser, player);
                            break;
                        case "3":
                            if (currentUser != null && player != null)
                            {
                                currentUser.Progress.Level = player.Level;
                                currentUser.Progress.Experience = player.Experience;
                                userManager.SaveCharacter(currentUser, player);
                                userManager.SaveUsers();
                            }
                            loggedIn = false;
                            currentUser = null;
                            player = null;
                            Console.WriteLine("\n>>> Wylogowano. <<<");
                            break;
                        case "4":
                            if (currentUser != null && player != null)
                            {
                                currentUser.Progress.Level = player.Level;
                                currentUser.Progress.Experience = player.Experience;
                                userManager.SaveCharacter(currentUser, player);
                            }
                            exit = true;
                            break;
                        default:
                            Console.WriteLine("\n>>> Nieprawidłowy wybór. <<<");
                            break;
                    }
                }
            }

            userManager.SaveUsers();
        }
    }
}