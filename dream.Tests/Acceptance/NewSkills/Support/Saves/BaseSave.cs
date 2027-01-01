using Dream.Tests.Server.Persistence.Migrations;

namespace Dream.Tests.Acceptance.NewSkills.Support.Saves;

// A database written by the game before the new skills: the base 5139049e, schema version 18. One character
// ("saved-hero": level 7, 40 in each attribute, gear worn and moved, a quickbar of their own, two potions dropped on
// the ground and one block placed) and the world it stood in. Taken from the file the server wrote; the gold was set
// to 250 by hand, as no command of the base gives gold.
internal static class BaseSave
{
    public const string Name = "saved-hero";

    public static MigrationTestDatabase Restore()
    {
        MigrationTestDatabase database = new();
        database.ExecuteScript("PRAGMA foreign_keys=OFF;\n" + Sql);
        return database;
    }

    private const string Sql = """
        BEGIN TRANSACTION;
        CREATE TABLE accounts (
            account_id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
            token_hash BLOB NOT NULL,
            created_utc TEXT NOT NULL,
            last_seen_utc TEXT NOT NULL, role INTEGER NOT NULL DEFAULT 0 CHECK (role IN (0, 1)), banned_until_utc TEXT NULL, ban_reason TEXT NULL, muted_until_utc TEXT NULL,
            CHECK (length(token_hash) = 32)
        );
        INSERT INTO "accounts" VALUES(1,X'0183B5562BF1028076919D2E554C7B95E9D72E9AEF4A41CD8CB3BEBF7F12E16C','2026-12-31T20:48:53.0260594Z','2026-12-31T20:48:53.0260594Z',0,NULL,NULL,NULL);
        CREATE TABLE character_presence (
          player_name TEXT NOT NULL PRIMARY KEY,
          world_id INTEGER NOT NULL REFERENCES worlds(world_id) ON DELETE CASCADE,
          expires_utc TEXT NOT NULL,
          CHECK (length(trim(player_name)) > 0));
        CREATE TABLE combat_formulas (
            formula_key TEXT NOT NULL PRIMARY KEY,
            expression_text TEXT NOT NULL,
            description TEXT NOT NULL,
            enabled INTEGER NOT NULL DEFAULT 1,
            updated_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
            CHECK (length(trim(formula_key)) > 0),
            CHECK (length(trim(expression_text)) > 0),
            CHECK (length(trim(description)) > 0),
            CHECK (enabled IN (0, 1))
        );
        INSERT INTO "combat_formulas" VALUES('player.min_damage','5 + strength * 2','Player minimum melee damage.',1,'2026-12-31T20:48:51.297Z');
        INSERT INTO "combat_formulas" VALUES('player.max_damage','10 + strength * 4','Player maximum melee damage.',1,'2026-12-31T20:48:51.297Z');
        INSERT INTO "combat_formulas" VALUES('player.max_health','50 + vitality * 5','Player maximum health.',1,'2026-12-31T20:48:51.297Z');
        INSERT INTO "combat_formulas" VALUES('player.critical_damage','max_damage * 1.5','Critical hit damage.',1,'2026-12-31T20:48:51.297Z');
        INSERT INTO "combat_formulas" VALUES('player.critical_chance','0.15','Critical hit chance.',1,'2026-12-31T20:48:51.297Z');
        INSERT INTO "combat_formulas" VALUES('player.attack_interval_seconds','1.0 / attack_speed','Authoritative attack interval in seconds.',1,'2026-12-31T20:48:51.297Z');
        INSERT INTO "combat_formulas" VALUES('player.experience_to_next_level','100 + level * 50','Experience required to reach the next level.',1,'2026-12-31T20:48:51.297Z');
        INSERT INTO "combat_formulas" VALUES('enemy.experience_reward','enemy_level * 14','Experience granted for killing an enemy.',1,'2026-12-31T20:48:51.297Z');
        INSERT INTO "combat_formulas" VALUES('enemy.attack_damage','strength + 2','Enemy attack damage.',1,'2026-12-31T20:48:51.314Z');
        INSERT INTO "combat_formulas" VALUES('enemy.max_health','50 + vitality * 5','Enemy maximum health.',1,'2026-12-31T20:48:51.314Z');
        INSERT INTO "combat_formulas" VALUES('enemy.attack_interval_seconds','1.0 / attack_speed','Seconds between enemy attacks.',1,'2026-12-31T20:48:51.314Z');
        INSERT INTO "combat_formulas" VALUES('player.damage_taken_factor','100 / (100 + armor)','Share of incoming damage a player takes.',1,'2026-12-31T20:48:51.314Z');
        CREATE TABLE "cube_fracture_pieces" (
            world_id INTEGER NOT NULL,
            object_id INTEGER NOT NULL,
            origin_object_id INTEGER NOT NULL,
            piece_index INTEGER NOT NULL,
            owner_player_name TEXT NULL,
            parent_cell_x INTEGER NOT NULL,
            parent_cell_y INTEGER NOT NULL,
            parent_cell_z INTEGER NOT NULL,
            center_x REAL NOT NULL,
            center_y REAL NOT NULL,
            center_z REAL NOT NULL,
            side_length REAL NOT NULL,
            material_id TEXT NOT NULL,
            created_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
            updated_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
            PRIMARY KEY (world_id, object_id),
            FOREIGN KEY (world_id) REFERENCES worlds(world_id) ON DELETE CASCADE,
            FOREIGN KEY (owner_player_name) REFERENCES player_profiles(player_name) ON DELETE SET NULL,
            CHECK (piece_index >= 0),
            CHECK (owner_player_name IS NULL OR length(trim(owner_player_name)) > 0),
            CHECK (side_length > 0)
        );
        CREATE TABLE "enemy_instances" (
            world_id INTEGER NOT NULL,
            object_id INTEGER NOT NULL,
            enemy_kind TEXT NOT NULL,
            display_name TEXT NOT NULL,
            position_x REAL NOT NULL,
            position_y REAL NOT NULL,
            position_z REAL NOT NULL,
            facing_x REAL NOT NULL,
            facing_y REAL NOT NULL,
            facing_z REAL NOT NULL,
            current_hp INTEGER NOT NULL,
            max_hp INTEGER NOT NULL,
            strength INTEGER NOT NULL DEFAULT 10,
            agility INTEGER NOT NULL DEFAULT 10,
            vitality INTEGER NOT NULL DEFAULT 10,
            energy INTEGER NOT NULL DEFAULT 0,
            movement_speed REAL NOT NULL DEFAULT 2.8,
            attack_speed REAL NOT NULL DEFAULT 0.95,
            level INTEGER NOT NULL DEFAULT 1,
            created_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
            updated_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')), camp_key TEXT NULL,
            PRIMARY KEY (world_id, object_id),
            FOREIGN KEY (world_id) REFERENCES worlds(world_id) ON DELETE CASCADE,
            CHECK (length(trim(enemy_kind)) > 0),
            CHECK (length(trim(display_name)) > 0),
            CHECK (current_hp >= 0),
            CHECK (max_hp >= 1),
            CHECK (current_hp <= max_hp),
            CHECK (movement_speed >= 0),
            CHECK (attack_speed > 0),
            CHECK (level >= 1)
        );
        INSERT INTO "enemy_instances" VALUES(1,11,'Wolf','Wolf',4.999776458740234375e+01,1.0,4.998453521728515625e+01,-1.430617272853851319e-01,0.0,-9.89713788032531738e-01,100,100,10,10,10,0,3.0,5.555559992790222167e-01,1,'2026-12-31T20:48:53.1177795Z','2026-12-31T20:48:54.9643472Z','north-east-wolves');
        INSERT INTO "enemy_instances" VALUES(1,12,'Wolf','Wolf',4.998479843139648438e+01,1.0,4.999639129638671875e+01,-9.72960591316223144e-01,0.0,-2.309713214635849e-01,100,100,10,10,10,0,3.0,5.555559992790222167e-01,1,'2026-12-31T20:48:53.1186061Z','2026-12-31T20:48:54.9643472Z','south-west-wolves');
        INSERT INTO "enemy_instances" VALUES(1,13,'DireWolf','Dire Wolf',4.998784637451171875e+01,1.0,4.998784637451171875e+01,-7.0710676908493042e-01,0.0,-7.0710676908493042e-01,200,200,16,10,30,0,3.29999995231628418e+00,0.625,3,'2026-12-31T20:48:53.1189893Z','2026-12-31T20:48:54.9643472Z','south-east-dire-wolf');
        INSERT INTO "enemy_instances" VALUES(1,14,'Wolf','Wolf',49.9950065612793,1.0,4.998519515991210938e+01,-3.195950984954833984e-01,0.0,-9.47554290294647216e-01,100,100,10,10,10,0,3.0,5.555559992790222167e-01,1,'2026-12-31T20:48:53.1198225Z','2026-12-31T20:48:54.9643472Z','north-ridge-wolves');
        INSERT INTO "enemy_instances" VALUES(1,15,'Wolf','Wolf',4.999375152587890625e+01,1.0,4.998567962646484375e+01,-3.999220728874206543e-01,0.0,-9.165491461753845214e-01,100,100,10,10,10,0,3.0,5.555559992790222167e-01,1,'2026-12-31T20:48:53.1200607Z','2026-12-31T20:48:54.9643472Z','old-road-wolves');
        INSERT INTO "enemy_instances" VALUES(1,16,'Wolf','Wolf',4.998644638061523437e+01,1.0,4.999222564697265625e+01,-8.674306869506835937e-01,0.0,-0.497558057308197,100,100,10,10,10,0,3.0,5.555559992790222167e-01,1,'2026-12-31T20:48:53.1202574Z','2026-12-31T20:48:54.9643472Z','west-plain-wolves');
        INSERT INTO "enemy_instances" VALUES(1,17,'Wolf','Wolf',50.0,1.0,49.984375,0.0,0.0,-1.0,100,100,10,10,10,0,3.0,5.555559992790222167e-01,1,'2026-12-31T20:48:53.1203433Z','2026-12-31T20:48:54.9643472Z','east-wood-wolves');
        INSERT INTO "enemy_instances" VALUES(1,18,'Wolf','Wolf',4.998484039306640625e+01,1.0,4.999621200561523438e+01,-9.70171213150024415e-01,0.0,-2.424207478761672974e-01,100,100,10,10,10,0,3.0,5.555559992790222167e-01,1,'2026-12-31T20:48:53.1205712Z','2026-12-31T20:48:54.9643472Z','south-mire-wolves');
        INSERT INTO "enemy_instances" VALUES(1,19,'DireWolf','Dire Wolf',4.998496246337890625e+01,1.0,4.999167633056640625e+01,-8.749099969863891602e-01,0.0,-4.842855334281921387e-01,200,200,16,10,30,0,3.29999995231628418e+00,0.625,3,'2026-12-31T20:48:53.1207751Z','2026-12-31T20:48:54.9643472Z','south-fen-dire');
        INSERT INTO "enemy_instances" VALUES(1,20,'Wolf','Wolf',4.99966888427734375e+01,1.0,49.9847297668457,-2.119126915931701661e-01,0.0,-9.77288603782653809e-01,100,100,10,10,10,0,3.0,5.555559992790222167e-01,1,'2026-12-31T20:48:53.2565774Z','2026-12-31T20:48:54.9643472Z','north-east-wolves');
        INSERT INTO "enemy_instances" VALUES(1,21,'Wolf','Wolf',49.9847412109375,1.0,4.99966278076171875e+01,-9.76439118385314942e-01,0.0,-2.157930433750152588e-01,100,100,10,10,10,0,3.0,5.555559992790222167e-01,1,'2026-12-31T20:48:53.2567480Z','2026-12-31T20:48:54.9643472Z','south-west-wolves');
        INSERT INTO "enemy_instances" VALUES(1,22,'Wolf','Wolf',4.999407577514648438e+01,1.0,4.998554229736328125e+01,-3.791651725769042968e-01,0.0,-9.25329029560089111e-01,100,100,10,10,10,0,3.0,5.555559992790222167e-01,1,'2026-12-31T20:48:53.2569515Z','2026-12-31T20:48:54.9643472Z','north-ridge-wolves');
        INSERT INTO "enemy_instances" VALUES(1,23,'Wolf','Wolf',4.999251937866210938e+01,1.0,4.99862823486328125e+01,-4.787666201591491699e-01,0.0,-8.779422640800476075e-01,100,100,10,10,10,0,3.0,5.555559992790222167e-01,1,'2026-12-31T20:48:53.2571667Z','2026-12-31T20:48:54.9643472Z','old-road-wolves');
        INSERT INTO "enemy_instances" VALUES(1,24,'Wolf','Wolf',4.9986175537109375e+01,1.0,4.999271392822265625e+01,-8.846532702445983886e-01,0.0,-4.662494063377380371e-01,100,100,10,10,10,0,3.0,5.555559992790222167e-01,1,'2026-12-31T20:48:53.2573913Z','2026-12-31T20:48:54.9643472Z','west-plain-wolves');
        INSERT INTO "enemy_instances" VALUES(1,25,'Wolf','Wolf',4.999802017211914063e+01,1.0,4.998450088500976563e+01,-1.267085671424865723e-01,0.0,-9.91940021514892578e-01,100,100,10,10,10,0,3.0,5.555559992790222167e-01,1,'2026-12-31T20:48:53.2576109Z','2026-12-31T20:48:54.9643472Z','east-wood-wolves');
        INSERT INTO "enemy_instances" VALUES(1,26,'Wolf','Wolf',4.99846954345703125e+01,1.0,4.999684906005859375e+01,-9.79457020759582519e-01,0.0,-2.016529142856597901e-01,100,100,10,10,10,0,3.0,5.555559992790222167e-01,1,'2026-12-31T20:48:53.2578468Z','2026-12-31T20:48:54.9643472Z','south-mire-wolves');
        INSERT INTO "enemy_instances" VALUES(1,27,'DireWolf','Dire Wolf',4.998462677001953125e+01,1.0,4.999231338500976563e+01,-8.944272398948669434e-01,0.0,-4.472136199474334717e-01,200,200,16,10,30,0,3.29999995231628418e+00,0.625,3,'2026-12-31T20:48:53.2580677Z','2026-12-31T20:48:54.9643472Z','south-fen-dire');
        INSERT INTO "enemy_instances" VALUES(1,28,'Wolf','Wolf',4.9994354248046875e+01,1.0,4.998543167114257812e+01,-3.613502681255340576e-01,0.0,-9.32430148124694824e-01,100,100,10,10,10,0,3.0,5.555559992790222167e-01,1,'2026-12-31T20:48:53.2893394Z','2026-12-31T20:48:54.9643472Z','north-ridge-wolves');
        INSERT INTO "enemy_instances" VALUES(1,29,'Wolf','Wolf',4.999280166625976562e+01,1.0,4.998613357543945312e+01,-4.607376158237457276e-01,0.0,-8.87536466121673584e-01,100,100,10,10,10,0,3.0,5.555559992790222167e-01,1,'2026-12-31T20:48:53.2896612Z','2026-12-31T20:48:54.9643472Z','old-road-wolves');
        INSERT INTO "enemy_instances" VALUES(1,30,'Wolf','Wolf',4.998606491088867188e+01,1.0,4.99929351806640625e+01,-8.919228911399841309e-01,0.0,-4.52187567949295044e-01,100,100,10,10,10,0,3.0,5.555559992790222167e-01,1,'2026-12-31T20:48:53.2899041Z','2026-12-31T20:48:54.9643472Z','west-plain-wolves');
        INSERT INTO "enemy_instances" VALUES(1,31,'Wolf','Wolf',4.998450469970703125e+01,1.0,4.99980010986328125e+01,-9.91781830787658692e-01,0.0,-1.27940341830253601e-01,100,100,10,10,10,0,3.0,5.555559992790222167e-01,1,'2026-12-31T20:48:53.2900992Z','2026-12-31T20:48:54.9643472Z','south-mire-wolves');
        CREATE TABLE enemy_kinds (
            enemy_kind TEXT NOT NULL PRIMARY KEY,
            chase_speed REAL NOT NULL,
            patrol_speed REAL NOT NULL,
            attack_interval_seconds REAL NOT NULL,
            attack_range REAL NOT NULL,
            aggro_range REAL NOT NULL,
            updated_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
            CHECK (length(trim(enemy_kind)) > 0),
            CHECK (chase_speed > 0),
            CHECK (patrol_speed > 0 AND patrol_speed <= chase_speed),
            CHECK (attack_interval_seconds >= 0.05),
            CHECK (attack_range > 0),
            CHECK (aggro_range > 0)
        );
        INSERT INTO "enemy_kinds" VALUES('Wolf',3.0,1.0,1.8,1.35,10.0,'2026-12-31T20:48:51.316Z');
        INSERT INTO "enemy_kinds" VALUES('DireWolf',3.3,1.1,1.6,1.35,12.0,'2026-12-31T20:48:51.316Z');
        INSERT INTO "enemy_kinds" VALUES('AshenProwler',3.5,1.2,1.5,1.35,12.0,'2026-12-31T20:48:51.316Z');
        INSERT INTO "enemy_kinds" VALUES('GraveHowler',3.8,1.3,1.4,1.35,14.0,'2026-12-31T20:48:51.316Z');
        INSERT INTO "enemy_kinds" VALUES('RisenSkeleton',3.6,1.25,1.45,1.5,13.0,'2026-12-31T20:48:51.316Z');
        CREATE TABLE "item_instances" (
            world_id INTEGER NOT NULL,
            item_instance_id INTEGER NOT NULL,
            item_kind TEXT NOT NULL,
            display_name TEXT NOT NULL,
            visual_id TEXT NOT NULL,
            owner_player_name TEXT NULL,
            world_position_x REAL NULL,
            world_position_y REAL NULL,
            world_position_z REAL NULL,
            state TEXT NOT NULL,
            stack_count INTEGER NOT NULL DEFAULT 1,
            created_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
            updated_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')), rolled_modifiers TEXT NULL
            CHECK (rolled_modifiers IS NULL OR (length(rolled_modifiers) <= 1024 AND json_valid(rolled_modifiers))),
            PRIMARY KEY (world_id, item_instance_id),
            FOREIGN KEY (world_id) REFERENCES worlds(world_id) ON DELETE CASCADE,
            FOREIGN KEY (owner_player_name) REFERENCES player_profiles(player_name) ON DELETE SET NULL,
            CHECK (length(trim(item_kind)) > 0),
            CHECK (length(trim(display_name)) > 0),
            CHECK (length(trim(visual_id)) > 0),
            CHECK (length(trim(state)) > 0),
            CHECK (stack_count >= 1)
        );
        INSERT INTO "item_instances" VALUES(1,2,'tool.builder-hammer','Builder Hammer','held.tool.builder','Name saved-hero',NULL,NULL,NULL,'Inventory',1,'2026-12-31T20:48:53.0134288Z','2026-12-31T20:48:53.0186664Z',NULL);
        INSERT INTO "item_instances" VALUES(1,3,'tool.field-blade','Field Blade','held.tool.blade','Name saved-hero',NULL,NULL,NULL,'Inventory',1,'2026-12-31T20:48:53.0135335Z','2026-12-31T20:48:53.0204302Z',NULL);
        INSERT INTO "item_instances" VALUES(1,4,'tool.stone-maul','Stone Maul','held.tool.maul','Name saved-hero',NULL,NULL,NULL,'Inventory',1,'2026-12-31T20:48:53.0135466Z','2026-12-31T20:48:53.0208204Z',NULL);
        INSERT INTO "item_instances" VALUES(1,5,'tool.survey-lantern','Survey Lantern','held.tool.lantern','Name saved-hero',NULL,NULL,NULL,'Inventory',1,'2026-12-31T20:48:53.0135490Z','2026-12-31T20:48:53.0210261Z',NULL);
        INSERT INTO "item_instances" VALUES(1,6,'tool.torch','Torch','held.tool.torch','Name saved-hero',NULL,NULL,NULL,'Inventory',1,'2026-12-31T20:48:53.0135533Z','2026-12-31T20:48:53.0211575Z',NULL);
        INSERT INTO "item_instances" VALUES(1,7,'consumable.weak-heal','Weak Healing Draught','consumable.potion.heal','Name saved-hero',NULL,NULL,NULL,'Inventory',1,'2026-12-31T20:48:53.0135568Z','2026-12-31T20:48:53.0213218Z',NULL);
        INSERT INTO "item_instances" VALUES(1,8,'consumable.minor-heal','Minor Healing Draught','consumable.potion.heal','Name saved-hero',NULL,NULL,NULL,'Inventory',1,'2026-12-31T20:48:53.0135588Z','2026-12-31T20:48:53.0214245Z',NULL);
        INSERT INTO "item_instances" VALUES(1,9,'potion.health','Health Potion','consumable.potion.heal','Name saved-hero',NULL,NULL,NULL,'Inventory',1,'2026-12-31T20:48:53.0135616Z','2026-12-31T20:48:53.0215729Z',NULL);
        INSERT INTO "item_instances" VALUES(1,10,'potion.mana','Mana Potion','consumable.potion.mana','Name saved-hero',NULL,NULL,NULL,'Inventory',1,'2026-12-31T20:48:53.0135694Z','2026-12-31T20:48:53.0218312Z',NULL);
        INSERT INTO "item_instances" VALUES(1,32,'potion.health','Health Potion','consumable.potion.heal','Name saved-hero',NULL,NULL,NULL,'Inventory',1,'2026-12-31T20:48:53.3041110Z','2026-12-31T20:48:53.3054968Z',NULL);
        INSERT INTO "item_instances" VALUES(1,33,'potion.health','Health Potion','consumable.potion.heal','Name saved-hero',NULL,NULL,NULL,'Inventory',1,'2026-12-31T20:48:53.3041374Z','2026-12-31T20:48:53.3058078Z',NULL);
        INSERT INTO "item_instances" VALUES(1,34,'potion.health','Health Potion','consumable.potion.heal','Name saved-hero',NULL,NULL,NULL,'Inventory',1,'2026-12-31T20:48:53.3041546Z','2026-12-31T20:48:53.3061036Z',NULL);
        INSERT INTO "item_instances" VALUES(1,35,'gear.iron-band','Iron Band','worn.ring.iron-band','Name saved-hero',NULL,NULL,NULL,'Inventory',1,'2026-12-31T20:48:53.3133668Z','2026-12-31T20:48:53.3135145Z','{"v":1,"r":"Common","m":[["Strength","Flat",1]]}');
        INSERT INTO "item_instances" VALUES(1,36,'potion.mana','Mana Potion','consumable.potion.mana',NULL,4.520000076293945313e+01,1.0,44.5,'Ground',1,'2026-12-31T20:48:53.3185065Z','2026-12-31T20:48:53.3201620Z',NULL);
        INSERT INTO "item_instances" VALUES(1,37,'potion.mana','Mana Potion','consumable.potion.mana',NULL,4.39838409423828125e+01,1.0,4.497284317016601563e+01,'Ground',1,'2026-12-31T20:48:53.3193031Z','2026-12-31T20:48:53.3208134Z',NULL);
        CREATE TABLE "placed_cube_instances" (
            world_id INTEGER NOT NULL,
            object_id INTEGER NOT NULL,
            owner_player_name TEXT NULL,
            cell_x INTEGER NOT NULL,
            cell_y INTEGER NOT NULL,
            cell_z INTEGER NOT NULL,
            center_x REAL NULL,
            center_y REAL NULL,
            center_z REAL NULL,
            shape_kind TEXT NOT NULL DEFAULT 'SolidCube',
            material_id TEXT NOT NULL,
            current_health INTEGER NOT NULL,
            max_health INTEGER NOT NULL,
            created_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
            updated_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
            PRIMARY KEY (world_id, object_id),
            FOREIGN KEY (world_id) REFERENCES worlds(world_id) ON DELETE CASCADE,
            FOREIGN KEY (owner_player_name) REFERENCES player_profiles(player_name) ON DELETE SET NULL,
            CHECK (owner_player_name IS NULL OR length(trim(owner_player_name)) > 0),
            CHECK (current_health >= 0),
            CHECK (max_health >= 1),
            CHECK (current_health <= max_health)
        );
        INSERT INTO "placed_cube_instances" VALUES(1,38,'Name saved-hero',44,1,46,44.5,1.5,46.5,'SolidCube','Grass',100,100,'2026-12-31T20:48:53.9777843Z','2026-12-31T20:48:54.9643472Z');
        CREATE TABLE "player_inventory_slots" (
            world_id INTEGER NOT NULL,
            player_name TEXT NOT NULL,
            slot_index INTEGER NOT NULL,
            item_instance_id INTEGER NOT NULL,
            updated_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
            PRIMARY KEY (world_id, player_name, slot_index),
            FOREIGN KEY (world_id) REFERENCES worlds(world_id) ON DELETE CASCADE,
            FOREIGN KEY (player_name) REFERENCES player_profiles(player_name) ON DELETE CASCADE,
            FOREIGN KEY (world_id, item_instance_id) REFERENCES item_instances(world_id, item_instance_id) ON DELETE CASCADE,
            CHECK (length(trim(player_name)) > 0),
            CHECK (slot_index >= 0)
        );
        INSERT INTO "player_inventory_slots" VALUES(1,'Name saved-hero',2,3,'2026-12-31T20:48:53.0207362Z');
        INSERT INTO "player_inventory_slots" VALUES(1,'Name saved-hero',4,4,'2026-12-31T20:48:53.0209829Z');
        INSERT INTO "player_inventory_slots" VALUES(1,'Name saved-hero',6,5,'2026-12-31T20:48:53.0211312Z');
        INSERT INTO "player_inventory_slots" VALUES(1,'Name saved-hero',22,7,'2026-12-31T20:48:53.0213979Z');
        INSERT INTO "player_inventory_slots" VALUES(1,'Name saved-hero',24,9,'2026-12-31T20:48:53.0217901Z');
        INSERT INTO "player_inventory_slots" VALUES(1,'Name saved-hero',25,10,'2026-12-31T20:48:53.0229452Z');
        INSERT INTO "player_inventory_slots" VALUES(1,'Name saved-hero',100,2,'2026-12-31T20:48:53.0249502Z');
        INSERT INTO "player_inventory_slots" VALUES(1,'Name saved-hero',101,6,'2026-12-31T20:48:53.0250215Z');
        INSERT INTO "player_inventory_slots" VALUES(1,'Name saved-hero',0,32,'2026-12-31T20:48:53.3056888Z');
        INSERT INTO "player_inventory_slots" VALUES(1,'Name saved-hero',1,33,'2026-12-31T20:48:53.3058888Z');
        INSERT INTO "player_inventory_slots" VALUES(1,'Name saved-hero',7,34,'2026-12-31T20:48:53.3062965Z');
        INSERT INTO "player_inventory_slots" VALUES(1,'Name saved-hero',108,35,'2026-12-31T20:48:53.8383279Z');
        INSERT INTO "player_inventory_slots" VALUES(1,'Name saved-hero',40,8,'2026-12-31T20:48:53.9249291Z');
        CREATE TABLE player_profile_change_log (
            change_id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
            player_name TEXT NOT NULL,
            change_kind TEXT NOT NULL,
            previous_interaction_mode TEXT NULL,
            new_interaction_mode TEXT NULL,
            previous_strength INTEGER NULL,
            new_strength INTEGER NULL,
            previous_attack_speed REAL NULL,
            new_attack_speed REAL NULL,
            previous_vitality INTEGER NULL,
            new_vitality INTEGER NULL,
            changed_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
            FOREIGN KEY (player_name) REFERENCES player_profiles(player_name) ON DELETE CASCADE,
            CHECK (length(trim(player_name)) > 0),
            CHECK (length(trim(change_kind)) > 0)
        );
        CREATE TABLE player_profiles (
            player_name TEXT NOT NULL PRIMARY KEY,
            display_name TEXT NOT NULL,
            interaction_mode TEXT NOT NULL DEFAULT 'Building',
            strength INTEGER NOT NULL DEFAULT 10,
            agility INTEGER NOT NULL DEFAULT 10,
            vitality INTEGER NOT NULL DEFAULT 10,
            energy INTEGER NOT NULL DEFAULT 10,
            movement_speed REAL NOT NULL DEFAULT 6.0,
            attack_speed REAL NOT NULL DEFAULT 2.0,
            level INTEGER NOT NULL DEFAULT 1,
            experience INTEGER NOT NULL DEFAULT 0,
            current_hp INTEGER NOT NULL DEFAULT 100,
            max_hp INTEGER NOT NULL DEFAULT 100,
            created_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
            updated_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')), account_id INTEGER NULL
            REFERENCES accounts(account_id) ON DELETE SET NULL,
            CHECK (length(trim(player_name)) > 0),
            CHECK (length(trim(display_name)) > 0),
            CHECK (interaction_mode IN ('Building', 'Combat')),
            CHECK (strength >= 1),
            CHECK (agility >= 0),
            CHECK (vitality >= 1),
            CHECK (energy >= 0),
            CHECK (movement_speed > 0),
            CHECK (attack_speed > 0),
            CHECK (level >= 1),
            CHECK (experience >= 0),
            CHECK (max_hp >= 1),
            CHECK (current_hp >= 0),
            CHECK (current_hp <= max_hp)
        );
        INSERT INTO "player_profiles" VALUES('Name saved-hero','Name saved-hero','Building',40,40,40,40,6.0,2.0,7,0,250,250,'2026-12-31T20:48:52.9914879Z','2026-12-31T20:48:54.9532148Z',1);
        CREATE TABLE player_quests (
          world_id INTEGER NOT NULL,
          player_name TEXT NOT NULL,
          quest_key TEXT NOT NULL,
          state INTEGER NOT NULL,
          progress TEXT NOT NULL DEFAULT '',
          updated_utc TEXT NOT NULL,
          PRIMARY KEY (world_id, player_name, quest_key),
          FOREIGN KEY (world_id) REFERENCES worlds(world_id) ON DELETE CASCADE,
          FOREIGN KEY (player_name) REFERENCES player_profiles(player_name) ON DELETE CASCADE,
          CHECK (length(trim(player_name)) > 0),
          CHECK (length(trim(quest_key)) > 0),
          CHECK (state IN (1, 2)));
        CREATE TABLE player_quickbar_slots (
          world_id INTEGER NOT NULL,
          player_name TEXT NOT NULL,
          slot INTEGER NOT NULL,
          kind INTEGER NOT NULL,
          ref_key TEXT NOT NULL DEFAULT '',
          updated_utc TEXT NOT NULL,
          PRIMARY KEY (world_id, player_name, slot),
          FOREIGN KEY (world_id) REFERENCES worlds(world_id) ON DELETE CASCADE,
          FOREIGN KEY (player_name) REFERENCES player_profiles(player_name) ON DELETE CASCADE,
          CHECK (length(trim(player_name)) > 0),
          CHECK (slot BETWEEN 0 AND 5),
          CHECK (kind BETWEEN 0 AND 2));
        INSERT INTO "player_quickbar_slots" VALUES(1,'Name saved-hero',0,2,'potion.mana','2026-12-31T20:48:53.4891772Z');
        INSERT INTO "player_quickbar_slots" VALUES(1,'Name saved-hero',1,1,'skill.mend','2026-12-31T20:48:53.5604457Z');
        INSERT INTO "player_quickbar_slots" VALUES(1,'Name saved-hero',2,0,'','2026-12-31T20:48:53.5850864Z');
        INSERT INTO "player_quickbar_slots" VALUES(1,'Name saved-hero',3,1,'skill.bolt','2026-12-31T20:48:53.5989747Z');
        INSERT INTO "player_quickbar_slots" VALUES(1,'Name saved-hero',4,1,'skill.cleave','2026-12-31T20:48:53.6698431Z');
        INSERT INTO "player_quickbar_slots" VALUES(1,'Name saved-hero',5,2,'potion.health','2026-12-31T20:48:53.7576201Z');
        CREATE TABLE "player_starter_grants" (
            world_id INTEGER NOT NULL,
            player_name TEXT NOT NULL,
            kit_version INTEGER NOT NULL,
            updated_utc TEXT NOT NULL,
            PRIMARY KEY (world_id, player_name),
            FOREIGN KEY (world_id) REFERENCES worlds(world_id) ON DELETE CASCADE,
            FOREIGN KEY (player_name) REFERENCES player_profiles(player_name) ON DELETE CASCADE,
            CHECK (length(trim(player_name)) > 0),
            CHECK (kit_version >= 0)
        );
        INSERT INTO "player_starter_grants" VALUES(1,'Name saved-hero',4,'2026-12-31T20:48:53.0256703Z');
        CREATE TABLE player_wallets (
          world_id INTEGER NOT NULL,
          player_name TEXT NOT NULL,
          gold INTEGER NOT NULL DEFAULT 0,
          updated_utc TEXT NOT NULL,
          PRIMARY KEY (world_id, player_name),
          FOREIGN KEY (world_id) REFERENCES worlds(world_id) ON DELETE CASCADE,
          FOREIGN KEY (player_name) REFERENCES player_profiles(player_name) ON DELETE CASCADE,
          CHECK (length(trim(player_name)) > 0),
          CHECK (gold >= 0));
        INSERT INTO "player_wallets" VALUES(1,'Name saved-hero',250,'2026-12-31T20:48:53.3060613Z');
        CREATE TABLE "player_world_state" (
            world_id INTEGER NOT NULL,
            player_name TEXT NOT NULL,
            position_x REAL NOT NULL,
            position_y REAL NOT NULL,
            position_z REAL NOT NULL,
            facing_x REAL NOT NULL,
            facing_y REAL NOT NULL,
            facing_z REAL NOT NULL,
            current_hp INTEGER NOT NULL DEFAULT 100,
            current_energy INTEGER NOT NULL DEFAULT 10,
            updated_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
            PRIMARY KEY (world_id, player_name),
            FOREIGN KEY (world_id) REFERENCES worlds(world_id) ON DELETE CASCADE,
            FOREIGN KEY (player_name) REFERENCES player_profiles(player_name) ON DELETE CASCADE,
            CHECK (length(trim(player_name)) > 0)
        );
        INSERT INTO "player_world_state" VALUES(1,'Name saved-hero',44.5,1.5,44.5,1.0,0.0,0.0,250,280,'2026-12-31T20:48:54.9516929Z');
        CREATE TABLE schema_version (version INTEGER NOT NULL PRIMARY KEY, name TEXT NOT NULL, applied_utc TEXT NOT NULL);
        INSERT INTO "schema_version" VALUES(1,'baseline','2026-12-31T20:48:51.2985705Z');
        INSERT INTO "schema_version" VALUES(2,'player_starter_grants','2026-12-31T20:48:51.3008776Z');
        INSERT INTO "schema_version" VALUES(3,'worlds','2026-12-31T20:48:51.3090079Z');
        INSERT INTO "schema_version" VALUES(4,'drop_busy_table_updated_utc_indexes','2026-12-31T20:48:51.3090743Z');
        INSERT INTO "schema_version" VALUES(5,'object_ids','2026-12-31T20:48:51.3126822Z');
        INSERT INTO "schema_version" VALUES(6,'terrain','2026-12-31T20:48:51.3128390Z');
        INSERT INTO "schema_version" VALUES(7,'accounts','2026-12-31T20:48:51.3138159Z');
        INSERT INTO "schema_version" VALUES(8,'item_rolls','2026-12-31T20:48:51.3143206Z');
        INSERT INTO "schema_version" VALUES(9,'enemy_formulas','2026-12-31T20:48:51.3143695Z');
        INSERT INTO "schema_version" VALUES(10,'bag_grid','2026-12-31T20:48:51.3144305Z');
        INSERT INTO "schema_version" VALUES(11,'spawn_camps','2026-12-31T20:48:51.3147695Z');
        INSERT INTO "schema_version" VALUES(12,'ground_items_wallets','2026-12-31T20:48:51.3150054Z');
        INSERT INTO "schema_version" VALUES(13,'quickbar_mana','2026-12-31T20:48:51.3150616Z');
        INSERT INTO "schema_version" VALUES(14,'party_quests_admin','2026-12-31T20:48:51.3165700Z');
        INSERT INTO "schema_version" VALUES(15,'attribute_origin','2026-12-31T20:48:51.3166333Z');
        INSERT INTO "schema_version" VALUES(16,'item_visual_ids','2026-12-31T20:48:51.3167919Z');
        INSERT INTO "schema_version" VALUES(17,'enemy_kinds','2026-12-31T20:48:51.3169224Z');
        INSERT INTO "schema_version" VALUES(18,'risen_skeleton_kind','2026-12-31T20:48:51.3169414Z');
        CREATE TABLE terrain_cell_overrides (
            world_id INTEGER NOT NULL,
            object_id INTEGER NOT NULL,
            cell_x INTEGER NOT NULL,
            cell_y INTEGER NOT NULL,
            cell_z INTEGER NOT NULL,
            kind INTEGER NOT NULL,
            cell_data BLOB NULL,
            created_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
            updated_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
            PRIMARY KEY (world_id, object_id),
            FOREIGN KEY (world_id) REFERENCES worlds(world_id) ON DELETE CASCADE,
            CHECK (object_id >= 1),
            CHECK (cell_x >= 0 AND cell_y >= 1 AND cell_z >= 0),
            CHECK (kind IN (0, 1)),
            CHECK ((kind = 0 AND cell_data IS NULL) OR (kind = 1 AND cell_data IS NOT NULL))
        );
        CREATE TABLE terrain_chunks (
            world_id INTEGER NOT NULL,
            chunk_x INTEGER NOT NULL,
            chunk_z INTEGER NOT NULL,
            format_version INTEGER NOT NULL,
            cell_count INTEGER NOT NULL,
            data BLOB NOT NULL,
            updated_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
            PRIMARY KEY (world_id, chunk_x, chunk_z),
            FOREIGN KEY (world_id) REFERENCES worlds(world_id) ON DELETE CASCADE,
            CHECK (chunk_x >= 0 AND chunk_z >= 0),
            CHECK (format_version >= 1),
            CHECK (cell_count >= 0),
            CHECK (length(data) >= 23)
        ) WITHOUT ROWID;
        CREATE TABLE world_metadata (key TEXT NOT NULL PRIMARY KEY, value TEXT NOT NULL);
        CREATE TABLE worlds (
            world_id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
            name TEXT NOT NULL,
            width INTEGER NOT NULL,
            height INTEGER NOT NULL,
            depth INTEGER NOT NULL,
            map_source TEXT NOT NULL,
            generator_key TEXT NOT NULL,
            generator_version INTEGER NOT NULL,
            seed TEXT NULL,
            world_time_ticks INTEGER NOT NULL DEFAULT 0,
            created_schema_version INTEGER NOT NULL,
            created_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
            updated_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')), next_object_id INTEGER NOT NULL DEFAULT 1,
            CHECK (length(trim(name)) > 0),
            CHECK (width >= 1 AND height >= 1 AND depth >= 1),
            CHECK (map_source IN ('generated', 'stored')),
            CHECK (length(trim(generator_key)) > 0),
            CHECK (generator_version >= 1),
            CHECK (created_schema_version >= 1)
        );
        INSERT INTO "worlds" VALUES(1,'default',56,8,56,'generated','natural',1,'1439629471032513052',204,3,'2026-12-31T20:48:51.300Z','2026-12-31T20:48:51.3247840Z',39);
        CREATE INDEX ix_player_profiles_updated_utc
            ON player_profiles (updated_utc);
        CREATE INDEX ix_player_profile_change_log_player_name_changed_utc
            ON player_profile_change_log (player_name, changed_utc DESC);
        CREATE UNIQUE INDEX ux_worlds_name ON worlds (name COLLATE NOCASE);
        CREATE INDEX ix_player_world_state_updated_utc
            ON player_world_state (updated_utc);
        CREATE INDEX ix_item_instances_owner_player_name
            ON item_instances (owner_player_name);
        CREATE INDEX ix_item_instances_updated_utc
            ON item_instances (updated_utc);
        CREATE INDEX ix_placed_cube_instances_owner_player_name
            ON placed_cube_instances (owner_player_name);
        CREATE UNIQUE INDEX ux_cube_fracture_pieces_origin
            ON cube_fracture_pieces (world_id, origin_object_id, piece_index);
        CREATE INDEX ix_cube_fracture_pieces_owner_player_name
            ON cube_fracture_pieces (owner_player_name);
        CREATE INDEX ix_cube_fracture_pieces_parent_cell
            ON cube_fracture_pieces (world_id, parent_cell_x, parent_cell_y, parent_cell_z);
        CREATE UNIQUE INDEX ux_terrain_cell_overrides_cell
            ON terrain_cell_overrides (world_id, cell_x, cell_y, cell_z);
        CREATE UNIQUE INDEX ux_accounts_token_hash ON accounts (token_hash);
        CREATE INDEX ix_player_profiles_account_id
            ON player_profiles (account_id) WHERE account_id IS NOT NULL;
        CREATE UNIQUE INDEX ux_player_profiles_display_name
            ON player_profiles (display_name COLLATE NOCASE);
        CREATE UNIQUE INDEX ux_player_inventory_slots_item
          ON player_inventory_slots (world_id, item_instance_id);
        CREATE INDEX ix_item_instances_ground ON item_instances (world_id) WHERE state = 'Ground';
        CREATE TRIGGER trg_player_profiles_set_updated_utc
        AFTER UPDATE ON player_profiles
        FOR EACH ROW
        WHEN NEW.updated_utc = OLD.updated_utc
        BEGIN
            UPDATE player_profiles
            SET updated_utc = strftime('%Y-%m-%dT%H:%M:%fZ', 'now')
            WHERE player_name = NEW.player_name;
        END;
        CREATE TRIGGER trg_placed_cube_instances_advance_object_id AFTER INSERT ON placed_cube_instances BEGIN
            UPDATE worlds SET next_object_id = NEW.object_id + 1
            WHERE world_id = NEW.world_id AND next_object_id <= NEW.object_id;
        END;
        CREATE TRIGGER trg_cube_fracture_pieces_advance_object_id AFTER INSERT ON cube_fracture_pieces BEGIN
            UPDATE worlds SET next_object_id = NEW.object_id + 1
            WHERE world_id = NEW.world_id AND next_object_id <= NEW.object_id;
        END;
        CREATE TRIGGER trg_enemy_instances_advance_object_id AFTER INSERT ON enemy_instances BEGIN
            UPDATE worlds SET next_object_id = NEW.object_id + 1
            WHERE world_id = NEW.world_id AND next_object_id <= NEW.object_id;
        END;
        CREATE TRIGGER trg_item_instances_advance_object_id AFTER INSERT ON item_instances BEGIN
            UPDATE worlds SET next_object_id = NEW.item_instance_id + 1
            WHERE world_id = NEW.world_id AND next_object_id <= NEW.item_instance_id;
        END;
        CREATE TRIGGER trg_terrain_cell_overrides_advance_object_id AFTER INSERT ON terrain_cell_overrides BEGIN
            UPDATE worlds SET next_object_id = NEW.object_id + 1
            WHERE world_id = NEW.world_id AND next_object_id <= NEW.object_id;
        END;
        DELETE FROM "sqlite_sequence";
        INSERT INTO "sqlite_sequence" VALUES('worlds',1);
        INSERT INTO "sqlite_sequence" VALUES('accounts',1);
        COMMIT;
        """;
}
