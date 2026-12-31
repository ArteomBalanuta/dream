using System.Text.RegularExpressions;
using Dream.Server;
using Dream.Server.Persistence;
using Dream.Simulation.Persistence;
using Dream.Tests.Server.Persistence.Migrations;
using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Pins;

public sealed class R134_SavesAreLoadedAndWrittenAsAtTheBaseTests
{
    private const string Name = "Arel";

    // A settings file as the base 7257adee writes it, with every value off its default.
    private const string SettingsAtTheBase =
        """
        # Desktop client startup + settings defaults
        host=10.1.2.3
        port=6001
        player_name=Arel
        host_port=6002
        field_of_view=82
        mouse_sensitivity=3.25
        camera_view=isometric
        noclip_speed=22
        damage_text_size=1.25
        damage_text_speed=0.75
        damage_text_crit_depth=1.5
        max_fps=90
        vsync=off
        window_mode=borderless
        msaa=2
        admin_hud=1
        ui_scale=2.25
        camera_edge_pan=0
        camera_edge_margin=12
        camera_pan_speed=18
        camera_confine=always
        camera_anchor=free
        camera_return_seconds=2.5
        camera_rotate_sensitivity=0.45
        camera_snap_step=45
        camera_snap_on_release=1
        camera_key_rotate_left=n
        camera_key_rotate_right=m
        camera_key_rotate_drag=mouse4
        camera_zoom_step=1.25
        camera_invert_zoom=1
        audio_enabled=0
        volume_master=0.35
        volume_sfx=0.45
        volume_music=0.15
        volume_ui=0.25
        """;

    // A database that the base 7257adee wrote: one world, one character with its account, items, gold, quickbar,
    // quest, a placed cube, a piece of rubble and an enemy. The made-up fixed time is 2026-01-02T03:04:05.
    private static readonly string[] DatabaseAtTheBase =
    [
        """
        CREATE TABLE accounts ( account_id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT, token_hash BLOB NOT NULL, created_utc TEXT NOT NULL, last_seen_utc TEXT NOT NULL, role INTEGER NOT NULL DEFAULT 0 CHECK (role IN (0, 1)), banned_until_utc TEXT NULL, ban_reason TEXT NULL, muted_until_utc TEXT NULL, CHECK (length(token_hash) = 32) );
        """,
        """
        CREATE TABLE character_presence ( player_name TEXT NOT NULL PRIMARY KEY, world_id INTEGER NOT NULL REFERENCES worlds(world_id) ON DELETE CASCADE, expires_utc TEXT NOT NULL, CHECK (length(trim(player_name)) > 0));
        """,
        """
        CREATE TABLE combat_formulas ( formula_key TEXT NOT NULL PRIMARY KEY, expression_text TEXT NOT NULL, description TEXT NOT NULL, enabled INTEGER NOT NULL DEFAULT 1, updated_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')), CHECK (length(trim(formula_key)) > 0), CHECK (length(trim(expression_text)) > 0), CHECK (length(trim(description)) > 0), CHECK (enabled IN (0, 1)) );
        """,
        """
        CREATE TABLE "cube_fracture_pieces" ( world_id INTEGER NOT NULL, object_id INTEGER NOT NULL, origin_object_id INTEGER NOT NULL, piece_index INTEGER NOT NULL, owner_player_name TEXT NULL, parent_cell_x INTEGER NOT NULL, parent_cell_y INTEGER NOT NULL, parent_cell_z INTEGER NOT NULL, center_x REAL NOT NULL, center_y REAL NOT NULL, center_z REAL NOT NULL, side_length REAL NOT NULL, material_id TEXT NOT NULL, created_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')), updated_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')), PRIMARY KEY (world_id, object_id), FOREIGN KEY (world_id) REFERENCES worlds(world_id) ON DELETE CASCADE, FOREIGN KEY (owner_player_name) REFERENCES player_profiles(player_name) ON DELETE SET NULL, CHECK (piece_index >= 0), CHECK (owner_player_name IS NULL OR length(trim(owner_player_name)) > 0), CHECK (side_length > 0) );
        """,
        """
        CREATE TABLE "enemy_instances" ( world_id INTEGER NOT NULL, object_id INTEGER NOT NULL, enemy_kind TEXT NOT NULL, display_name TEXT NOT NULL, position_x REAL NOT NULL, position_y REAL NOT NULL, position_z REAL NOT NULL, facing_x REAL NOT NULL, facing_y REAL NOT NULL, facing_z REAL NOT NULL, current_hp INTEGER NOT NULL, max_hp INTEGER NOT NULL, strength INTEGER NOT NULL DEFAULT 10, agility INTEGER NOT NULL DEFAULT 10, vitality INTEGER NOT NULL DEFAULT 10, energy INTEGER NOT NULL DEFAULT 0, movement_speed REAL NOT NULL DEFAULT 2.8, attack_speed REAL NOT NULL DEFAULT 0.95, level INTEGER NOT NULL DEFAULT 1, created_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')), updated_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')), camp_key TEXT NULL, PRIMARY KEY (world_id, object_id), FOREIGN KEY (world_id) REFERENCES worlds(world_id) ON DELETE CASCADE, CHECK (length(trim(enemy_kind)) > 0), CHECK (length(trim(display_name)) > 0), CHECK (current_hp >= 0), CHECK (max_hp >= 1), CHECK (current_hp <= max_hp), CHECK (movement_speed >= 0), CHECK (attack_speed > 0), CHECK (level >= 1) );
        """,
        """
        CREATE TABLE enemy_kinds ( enemy_kind TEXT NOT NULL PRIMARY KEY, chase_speed REAL NOT NULL, patrol_speed REAL NOT NULL, attack_interval_seconds REAL NOT NULL, attack_range REAL NOT NULL, aggro_range REAL NOT NULL, updated_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')), CHECK (length(trim(enemy_kind)) > 0), CHECK (chase_speed > 0), CHECK (patrol_speed > 0 AND patrol_speed <= chase_speed), CHECK (attack_interval_seconds >= 0.05), CHECK (attack_range > 0), CHECK (aggro_range > 0) );
        """,
        """
        CREATE TABLE "item_instances" ( world_id INTEGER NOT NULL, item_instance_id INTEGER NOT NULL, item_kind TEXT NOT NULL, display_name TEXT NOT NULL, visual_id TEXT NOT NULL, owner_player_name TEXT NULL, world_position_x REAL NULL, world_position_y REAL NULL, world_position_z REAL NULL, state TEXT NOT NULL, stack_count INTEGER NOT NULL DEFAULT 1, created_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')), updated_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')), rolled_modifiers TEXT NULL CHECK (rolled_modifiers IS NULL OR (length(rolled_modifiers) <= 1024 AND json_valid(rolled_modifiers))), PRIMARY KEY (world_id, item_instance_id), FOREIGN KEY (world_id) REFERENCES worlds(world_id) ON DELETE CASCADE, FOREIGN KEY (owner_player_name) REFERENCES player_profiles(player_name) ON DELETE SET NULL, CHECK (length(trim(item_kind)) > 0), CHECK (length(trim(display_name)) > 0), CHECK (length(trim(visual_id)) > 0), CHECK (length(trim(state)) > 0), CHECK (stack_count >= 1) );
        """,
        """
        CREATE TABLE "placed_cube_instances" ( world_id INTEGER NOT NULL, object_id INTEGER NOT NULL, owner_player_name TEXT NULL, cell_x INTEGER NOT NULL, cell_y INTEGER NOT NULL, cell_z INTEGER NOT NULL, center_x REAL NULL, center_y REAL NULL, center_z REAL NULL, shape_kind TEXT NOT NULL DEFAULT 'SolidCube', material_id TEXT NOT NULL, current_health INTEGER NOT NULL, max_health INTEGER NOT NULL, created_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')), updated_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')), PRIMARY KEY (world_id, object_id), FOREIGN KEY (world_id) REFERENCES worlds(world_id) ON DELETE CASCADE, FOREIGN KEY (owner_player_name) REFERENCES player_profiles(player_name) ON DELETE SET NULL, CHECK (owner_player_name IS NULL OR length(trim(owner_player_name)) > 0), CHECK (current_health >= 0), CHECK (max_health >= 1), CHECK (current_health <= max_health) );
        """,
        """
        CREATE TABLE "player_inventory_slots" ( world_id INTEGER NOT NULL, player_name TEXT NOT NULL, slot_index INTEGER NOT NULL, item_instance_id INTEGER NOT NULL, updated_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')), PRIMARY KEY (world_id, player_name, slot_index), FOREIGN KEY (world_id) REFERENCES worlds(world_id) ON DELETE CASCADE, FOREIGN KEY (player_name) REFERENCES player_profiles(player_name) ON DELETE CASCADE, FOREIGN KEY (world_id, item_instance_id) REFERENCES item_instances(world_id, item_instance_id) ON DELETE CASCADE, CHECK (length(trim(player_name)) > 0), CHECK (slot_index >= 0) );
        """,
        """
        CREATE TABLE player_profile_change_log ( change_id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT, player_name TEXT NOT NULL, change_kind TEXT NOT NULL, previous_interaction_mode TEXT NULL, new_interaction_mode TEXT NULL, previous_strength INTEGER NULL, new_strength INTEGER NULL, previous_attack_speed REAL NULL, new_attack_speed REAL NULL, previous_vitality INTEGER NULL, new_vitality INTEGER NULL, changed_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')), FOREIGN KEY (player_name) REFERENCES player_profiles(player_name) ON DELETE CASCADE, CHECK (length(trim(player_name)) > 0), CHECK (length(trim(change_kind)) > 0) );
        """,
        """
        CREATE TABLE player_profiles ( player_name TEXT NOT NULL PRIMARY KEY, display_name TEXT NOT NULL, interaction_mode TEXT NOT NULL DEFAULT 'Building', strength INTEGER NOT NULL DEFAULT 10, agility INTEGER NOT NULL DEFAULT 10, vitality INTEGER NOT NULL DEFAULT 10, energy INTEGER NOT NULL DEFAULT 10, movement_speed REAL NOT NULL DEFAULT 6.0, attack_speed REAL NOT NULL DEFAULT 2.0, level INTEGER NOT NULL DEFAULT 1, experience INTEGER NOT NULL DEFAULT 0, current_hp INTEGER NOT NULL DEFAULT 100, max_hp INTEGER NOT NULL DEFAULT 100, created_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')), updated_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')), account_id INTEGER NULL REFERENCES accounts(account_id) ON DELETE SET NULL, CHECK (length(trim(player_name)) > 0), CHECK (length(trim(display_name)) > 0), CHECK (interaction_mode IN ('Building', 'Combat')), CHECK (strength >= 1), CHECK (agility >= 0), CHECK (vitality >= 1), CHECK (energy >= 0), CHECK (movement_speed > 0), CHECK (attack_speed > 0), CHECK (level >= 1), CHECK (experience >= 0), CHECK (max_hp >= 1), CHECK (current_hp >= 0), CHECK (current_hp <= max_hp) );
        """,
        """
        CREATE TABLE player_quests ( world_id INTEGER NOT NULL, player_name TEXT NOT NULL, quest_key TEXT NOT NULL, state INTEGER NOT NULL, progress TEXT NOT NULL DEFAULT '', updated_utc TEXT NOT NULL, PRIMARY KEY (world_id, player_name, quest_key), FOREIGN KEY (world_id) REFERENCES worlds(world_id) ON DELETE CASCADE, FOREIGN KEY (player_name) REFERENCES player_profiles(player_name) ON DELETE CASCADE, CHECK (length(trim(player_name)) > 0), CHECK (length(trim(quest_key)) > 0), CHECK (state IN (1, 2)));
        """,
        """
        CREATE TABLE player_quickbar_slots ( world_id INTEGER NOT NULL, player_name TEXT NOT NULL, slot INTEGER NOT NULL, kind INTEGER NOT NULL, ref_key TEXT NOT NULL DEFAULT '', updated_utc TEXT NOT NULL, PRIMARY KEY (world_id, player_name, slot), FOREIGN KEY (world_id) REFERENCES worlds(world_id) ON DELETE CASCADE, FOREIGN KEY (player_name) REFERENCES player_profiles(player_name) ON DELETE CASCADE, CHECK (length(trim(player_name)) > 0), CHECK (slot BETWEEN 0 AND 5), CHECK (kind BETWEEN 0 AND 2));
        """,
        """
        CREATE TABLE "player_starter_grants" ( world_id INTEGER NOT NULL, player_name TEXT NOT NULL, kit_version INTEGER NOT NULL, updated_utc TEXT NOT NULL, PRIMARY KEY (world_id, player_name), FOREIGN KEY (world_id) REFERENCES worlds(world_id) ON DELETE CASCADE, FOREIGN KEY (player_name) REFERENCES player_profiles(player_name) ON DELETE CASCADE, CHECK (length(trim(player_name)) > 0), CHECK (kit_version >= 0) );
        """,
        """
        CREATE TABLE player_wallets ( world_id INTEGER NOT NULL, player_name TEXT NOT NULL, gold INTEGER NOT NULL DEFAULT 0, updated_utc TEXT NOT NULL, PRIMARY KEY (world_id, player_name), FOREIGN KEY (world_id) REFERENCES worlds(world_id) ON DELETE CASCADE, FOREIGN KEY (player_name) REFERENCES player_profiles(player_name) ON DELETE CASCADE, CHECK (length(trim(player_name)) > 0), CHECK (gold >= 0));
        """,
        """
        CREATE TABLE "player_world_state" ( world_id INTEGER NOT NULL, player_name TEXT NOT NULL, position_x REAL NOT NULL, position_y REAL NOT NULL, position_z REAL NOT NULL, facing_x REAL NOT NULL, facing_y REAL NOT NULL, facing_z REAL NOT NULL, current_hp INTEGER NOT NULL DEFAULT 100, current_energy INTEGER NOT NULL DEFAULT 10, updated_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')), PRIMARY KEY (world_id, player_name), FOREIGN KEY (world_id) REFERENCES worlds(world_id) ON DELETE CASCADE, FOREIGN KEY (player_name) REFERENCES player_profiles(player_name) ON DELETE CASCADE, CHECK (length(trim(player_name)) > 0) );
        """,
        """
        CREATE TABLE schema_version (version INTEGER NOT NULL PRIMARY KEY, name TEXT NOT NULL, applied_utc TEXT NOT NULL);
        """,
        """
        CREATE TABLE terrain_cell_overrides ( world_id INTEGER NOT NULL, object_id INTEGER NOT NULL, cell_x INTEGER NOT NULL, cell_y INTEGER NOT NULL, cell_z INTEGER NOT NULL, kind INTEGER NOT NULL, cell_data BLOB NULL, created_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')), updated_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')), PRIMARY KEY (world_id, object_id), FOREIGN KEY (world_id) REFERENCES worlds(world_id) ON DELETE CASCADE, CHECK (object_id >= 1), CHECK (cell_x >= 0 AND cell_y >= 1 AND cell_z >= 0), CHECK (kind IN (0, 1)), CHECK ((kind = 0 AND cell_data IS NULL) OR (kind = 1 AND cell_data IS NOT NULL)) );
        """,
        """
        CREATE TABLE terrain_chunks ( world_id INTEGER NOT NULL, chunk_x INTEGER NOT NULL, chunk_z INTEGER NOT NULL, format_version INTEGER NOT NULL, cell_count INTEGER NOT NULL, data BLOB NOT NULL, updated_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')), PRIMARY KEY (world_id, chunk_x, chunk_z), FOREIGN KEY (world_id) REFERENCES worlds(world_id) ON DELETE CASCADE, CHECK (chunk_x >= 0 AND chunk_z >= 0), CHECK (format_version >= 1), CHECK (cell_count >= 0), CHECK (length(data) >= 23) ) WITHOUT ROWID;
        """,
        """
        CREATE TABLE world_metadata (key TEXT NOT NULL PRIMARY KEY, value TEXT NOT NULL);
        """,
        """
        CREATE TABLE worlds ( world_id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT, name TEXT NOT NULL, width INTEGER NOT NULL, height INTEGER NOT NULL, depth INTEGER NOT NULL, map_source TEXT NOT NULL, generator_key TEXT NOT NULL, generator_version INTEGER NOT NULL, seed TEXT NULL, world_time_ticks INTEGER NOT NULL DEFAULT 0, created_schema_version INTEGER NOT NULL, created_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')), updated_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')), next_object_id INTEGER NOT NULL DEFAULT 1, CHECK (length(trim(name)) > 0), CHECK (width >= 1 AND height >= 1 AND depth >= 1), CHECK (map_source IN ('generated', 'stored')), CHECK (length(trim(generator_key)) > 0), CHECK (generator_version >= 1), CHECK (created_schema_version >= 1) );
        """,
        """
        CREATE INDEX ix_cube_fracture_pieces_owner_player_name ON cube_fracture_pieces (owner_player_name);
        """,
        """
        CREATE INDEX ix_cube_fracture_pieces_parent_cell ON cube_fracture_pieces (world_id, parent_cell_x, parent_cell_y, parent_cell_z);
        """,
        """
        CREATE INDEX ix_item_instances_ground ON item_instances (world_id) WHERE state = 'Ground';
        """,
        """
        CREATE INDEX ix_item_instances_owner_player_name ON item_instances (owner_player_name);
        """,
        """
        CREATE INDEX ix_item_instances_updated_utc ON item_instances (updated_utc);
        """,
        """
        CREATE INDEX ix_placed_cube_instances_owner_player_name ON placed_cube_instances (owner_player_name);
        """,
        """
        CREATE INDEX ix_player_profile_change_log_player_name_changed_utc ON player_profile_change_log (player_name, changed_utc DESC);
        """,
        """
        CREATE INDEX ix_player_profiles_account_id ON player_profiles (account_id) WHERE account_id IS NOT NULL;
        """,
        """
        CREATE INDEX ix_player_profiles_updated_utc ON player_profiles (updated_utc);
        """,
        """
        CREATE INDEX ix_player_world_state_updated_utc ON player_world_state (updated_utc);
        """,
        """
        CREATE UNIQUE INDEX ux_accounts_token_hash ON accounts (token_hash);
        """,
        """
        CREATE UNIQUE INDEX ux_cube_fracture_pieces_origin ON cube_fracture_pieces (world_id, origin_object_id, piece_index);
        """,
        """
        CREATE UNIQUE INDEX ux_player_inventory_slots_item ON player_inventory_slots (world_id, item_instance_id);
        """,
        """
        CREATE UNIQUE INDEX ux_player_profiles_display_name ON player_profiles (display_name COLLATE NOCASE);
        """,
        """
        CREATE UNIQUE INDEX ux_terrain_cell_overrides_cell ON terrain_cell_overrides (world_id, cell_x, cell_y, cell_z);
        """,
        """
        CREATE UNIQUE INDEX ux_worlds_name ON worlds (name COLLATE NOCASE);
        """,
        """
        INSERT INTO accounts (account_id,token_hash,created_utc,last_seen_utc,role,banned_until_utc,ban_reason,muted_until_utc) VALUES (1,X'4717155F5A658FB117803DEFAD661FB3D72B566CC90B0E99F8AAFD5BA9327CB6','2026-01-02T03:04:05.0000000Z','2026-01-02T03:04:05.0000000Z',0,NULL,NULL,NULL);
        """,
        """
        INSERT INTO combat_formulas (formula_key,expression_text,description,enabled,updated_utc) VALUES ('enemy.attack_damage','strength + 2','Enemy attack damage.',1,'2026-12-31T09:38:47.157Z');
        """,
        """
        INSERT INTO combat_formulas (formula_key,expression_text,description,enabled,updated_utc) VALUES ('enemy.attack_interval_seconds','1.0 / attack_speed','Seconds between enemy attacks.',1,'2026-12-31T09:38:47.157Z');
        """,
        """
        INSERT INTO combat_formulas (formula_key,expression_text,description,enabled,updated_utc) VALUES ('enemy.experience_reward','enemy_level * 14','Experience granted for killing an enemy.',1,'2026-12-31T09:38:47.139Z');
        """,
        """
        INSERT INTO combat_formulas (formula_key,expression_text,description,enabled,updated_utc) VALUES ('enemy.max_health','50 + vitality * 5','Enemy maximum health.',1,'2026-12-31T09:38:47.157Z');
        """,
        """
        INSERT INTO combat_formulas (formula_key,expression_text,description,enabled,updated_utc) VALUES ('player.attack_interval_seconds','1.0 / attack_speed','Authoritative attack interval in seconds.',1,'2026-12-31T09:38:47.139Z');
        """,
        """
        INSERT INTO combat_formulas (formula_key,expression_text,description,enabled,updated_utc) VALUES ('player.critical_chance','0.15','Critical hit chance.',1,'2026-12-31T09:38:47.139Z');
        """,
        """
        INSERT INTO combat_formulas (formula_key,expression_text,description,enabled,updated_utc) VALUES ('player.critical_damage','max_damage * 1.5','Critical hit damage.',1,'2026-12-31T09:38:47.139Z');
        """,
        """
        INSERT INTO combat_formulas (formula_key,expression_text,description,enabled,updated_utc) VALUES ('player.damage_taken_factor','100 / (100 + armor)','Share of incoming damage a player takes.',1,'2026-12-31T09:38:47.157Z');
        """,
        """
        INSERT INTO combat_formulas (formula_key,expression_text,description,enabled,updated_utc) VALUES ('player.experience_to_next_level','100 + level * 50','Experience required to reach the next level.',1,'2026-12-31T09:38:47.139Z');
        """,
        """
        INSERT INTO combat_formulas (formula_key,expression_text,description,enabled,updated_utc) VALUES ('player.max_damage','10 + strength * 4','Player maximum melee damage.',1,'2026-12-31T09:38:47.139Z');
        """,
        """
        INSERT INTO combat_formulas (formula_key,expression_text,description,enabled,updated_utc) VALUES ('player.max_health','50 + vitality * 5','Player maximum health.',1,'2026-12-31T09:38:47.139Z');
        """,
        """
        INSERT INTO combat_formulas (formula_key,expression_text,description,enabled,updated_utc) VALUES ('player.min_damage','5 + strength * 2','Player minimum melee damage.',1,'2026-12-31T09:38:47.139Z');
        """,
        """
        INSERT INTO cube_fracture_pieces (world_id,object_id,origin_object_id,piece_index,owner_player_name,parent_cell_x,parent_cell_y,parent_cell_z,center_x,center_y,center_z,side_length,material_id,created_utc,updated_utc) VALUES (1,102,101,1,'Arel',3,1,4,3.25,1.25,4.25,0.5,'Stone','2026-01-02T03:04:05.0000000Z','2026-12-31T09:38:47.1976872Z');
        """,
        """
        INSERT INTO enemy_instances (world_id,object_id,enemy_kind,display_name,position_x,position_y,position_z,facing_x,facing_y,facing_z,current_hp,max_hp,strength,agility,vitality,energy,movement_speed,attack_speed,level,created_utc,updated_utc,camp_key) VALUES (1,103,'Wolf','Wolf',20,1,21,1,0,0,44,100,10,10,10,0,3,0.5555559992790222,1,'2026-01-02T03:04:05.0000000Z','2026-12-31T09:38:47.1983720Z','camp.a');
        """,
        """
        INSERT INTO enemy_kinds (enemy_kind,chase_speed,patrol_speed,attack_interval_seconds,attack_range,aggro_range,updated_utc) VALUES ('AshenProwler',3.5,1.2,1.5,1.35,12,'2026-12-31T09:38:47.159Z');
        """,
        """
        INSERT INTO enemy_kinds (enemy_kind,chase_speed,patrol_speed,attack_interval_seconds,attack_range,aggro_range,updated_utc) VALUES ('DireWolf',3.3,1.1,1.6,1.35,12,'2026-12-31T09:38:47.159Z');
        """,
        """
        INSERT INTO enemy_kinds (enemy_kind,chase_speed,patrol_speed,attack_interval_seconds,attack_range,aggro_range,updated_utc) VALUES ('GraveHowler',3.8,1.3,1.4,1.35,14,'2026-12-31T09:38:47.159Z');
        """,
        """
        INSERT INTO enemy_kinds (enemy_kind,chase_speed,patrol_speed,attack_interval_seconds,attack_range,aggro_range,updated_utc) VALUES ('RisenSkeleton',3.6,1.25,1.45,1.5,13,'2026-12-31T09:38:47.159Z');
        """,
        """
        INSERT INTO enemy_kinds (enemy_kind,chase_speed,patrol_speed,attack_interval_seconds,attack_range,aggro_range,updated_utc) VALUES ('Wolf',3,1,1.8,1.35,10,'2026-12-31T09:38:47.159Z');
        """,
        """
        INSERT INTO item_instances (world_id,item_instance_id,item_kind,display_name,visual_id,owner_player_name,world_position_x,world_position_y,world_position_z,state,stack_count,created_utc,updated_utc,rolled_modifiers) VALUES (1,11,'tool.torch','Torch','tool.torch','Arel',NULL,NULL,NULL,'Inventory',1,'2026-01-02T03:04:05.0000000Z','2026-12-31T09:38:47.1907607Z',NULL);
        """,
        """
        INSERT INTO item_instances (world_id,item_instance_id,item_kind,display_name,visual_id,owner_player_name,world_position_x,world_position_y,world_position_z,state,stack_count,created_utc,updated_utc,rolled_modifiers) VALUES (1,12,'gear.iron-blade','Iron Blade','gear.iron-blade','Arel',NULL,NULL,NULL,'Inventory',1,'2026-01-02T03:04:05.0000000Z','2026-12-31T09:38:47.1911029Z','{"v":1,"r":"Rare","m":[["Strength","Flat",8],["AttackSpeed","Flat",1.75]]}');
        """,
        """
        INSERT INTO item_instances (world_id,item_instance_id,item_kind,display_name,visual_id,owner_player_name,world_position_x,world_position_y,world_position_z,state,stack_count,created_utc,updated_utc,rolled_modifiers) VALUES (1,13,'potion.health','Health Potion','potion.health',NULL,5,1,6,'World',3,'2026-01-02T03:04:05.0000000Z','2026-12-31T09:38:47.1940350Z',NULL);
        """,
        """
        INSERT INTO placed_cube_instances (world_id,object_id,owner_player_name,cell_x,cell_y,cell_z,center_x,center_y,center_z,shape_kind,material_id,current_health,max_health,created_utc,updated_utc) VALUES (1,101,'Arel',3,1,4,3.5,1.5,4.5,'SolidCube','Stone',40,50,'2026-01-02T03:04:05.0000000Z','2026-12-31T09:38:47.1969981Z');
        """,
        """
        INSERT INTO player_inventory_slots (world_id,player_name,slot_index,item_instance_id,updated_utc) VALUES (1,'Arel',0,11,'2026-12-31T09:38:47.1948184Z');
        """,
        """
        INSERT INTO player_inventory_slots (world_id,player_name,slot_index,item_instance_id,updated_utc) VALUES (1,'Arel',9,12,'2026-12-31T09:38:47.1949240Z');
        """,
        """
        INSERT INTO player_profiles (player_name,display_name,interaction_mode,strength,agility,vitality,energy,movement_speed,attack_speed,level,experience,current_hp,max_hp,created_utc,updated_utc,account_id) VALUES ('Arel','Arel','Building',14,12,14,11,6.5,2.25,4,37,77,120,'2026-01-02T03:04:05.0000000Z','2026-12-31T09:38:47.199Z',1);
        """,
        """
        INSERT INTO player_quests (world_id,player_name,quest_key,state,progress,updated_utc) VALUES (1,'Arel','quest.wolves',1,'2','2026-01-02T03:04:05.0000000Z');
        """,
        """
        INSERT INTO player_quickbar_slots (world_id,player_name,slot,kind,ref_key,updated_utc) VALUES (1,'Arel',1,1,'skill.bolt','2026-12-31T09:38:47.1960340Z');
        """,
        """
        INSERT INTO player_starter_grants (world_id,player_name,kit_version,updated_utc) VALUES (1,'Arel',2,'2026-12-31T09:38:47.1952762Z');
        """,
        """
        INSERT INTO player_wallets (world_id,player_name,gold,updated_utc) VALUES (1,'Arel',345,'2026-12-31T09:38:47.1956352Z');
        """,
        """
        INSERT INTO player_world_state (world_id,player_name,position_x,position_y,position_z,facing_x,facing_y,facing_z,current_hp,current_energy,updated_utc) VALUES (1,'Arel',12.5,1.5,9.25,0,0,1,77,33,'2026-01-02T03:04:05.0000000Z');
        """,
        """
        INSERT INTO schema_version (version,name,applied_utc) VALUES (1,'baseline','2026-12-31T09:38:47.1408744Z');
        """,
        """
        INSERT INTO schema_version (version,name,applied_utc) VALUES (10,'bag_grid','2026-12-31T09:38:47.1574998Z');
        """,
        """
        INSERT INTO schema_version (version,name,applied_utc) VALUES (11,'spawn_camps','2026-12-31T09:38:47.1578566Z');
        """,
        """
        INSERT INTO schema_version (version,name,applied_utc) VALUES (12,'ground_items_wallets','2026-12-31T09:38:47.1580575Z');
        """,
        """
        INSERT INTO schema_version (version,name,applied_utc) VALUES (13,'quickbar_mana','2026-12-31T09:38:47.1581162Z');
        """,
        """
        INSERT INTO schema_version (version,name,applied_utc) VALUES (14,'party_quests_admin','2026-12-31T09:38:47.1595889Z');
        """,
        """
        INSERT INTO schema_version (version,name,applied_utc) VALUES (15,'attribute_origin','2026-12-31T09:38:47.1596363Z');
        """,
        """
        INSERT INTO schema_version (version,name,applied_utc) VALUES (16,'item_visual_ids','2026-12-31T09:38:47.1597906Z');
        """,
        """
        INSERT INTO schema_version (version,name,applied_utc) VALUES (17,'enemy_kinds','2026-12-31T09:38:47.1598936Z');
        """,
        """
        INSERT INTO schema_version (version,name,applied_utc) VALUES (18,'risen_skeleton_kind','2026-12-31T09:38:47.1599097Z');
        """,
        """
        INSERT INTO schema_version (version,name,applied_utc) VALUES (2,'player_starter_grants','2026-12-31T09:38:47.1435126Z');
        """,
        """
        INSERT INTO schema_version (version,name,applied_utc) VALUES (3,'worlds','2026-12-31T09:38:47.1517962Z');
        """,
        """
        INSERT INTO schema_version (version,name,applied_utc) VALUES (4,'drop_busy_table_updated_utc_indexes','2026-12-31T09:38:47.1518722Z');
        """,
        """
        INSERT INTO schema_version (version,name,applied_utc) VALUES (5,'object_ids','2026-12-31T09:38:47.1560140Z');
        """,
        """
        INSERT INTO schema_version (version,name,applied_utc) VALUES (6,'terrain','2026-12-31T09:38:47.1562038Z');
        """,
        """
        INSERT INTO schema_version (version,name,applied_utc) VALUES (7,'accounts','2026-12-31T09:38:47.1569830Z');
        """,
        """
        INSERT INTO schema_version (version,name,applied_utc) VALUES (8,'item_rolls','2026-12-31T09:38:47.1574135Z');
        """,
        """
        INSERT INTO schema_version (version,name,applied_utc) VALUES (9,'enemy_formulas','2026-12-31T09:38:47.1574494Z');
        """,
        """
        INSERT INTO worlds (world_id,name,width,height,depth,map_source,generator_key,generator_version,seed,world_time_ticks,created_schema_version,created_utc,updated_utc,next_object_id) VALUES (1,'default',56,8,56,'generated','natural',1,'7779334287818833427',0,3,'2026-12-31T09:38:47.142Z','2026-12-31T09:38:47.1678514Z',104);
        """,
        """
        CREATE TRIGGER trg_cube_fracture_pieces_advance_object_id AFTER INSERT ON cube_fracture_pieces BEGIN UPDATE worlds SET next_object_id = NEW.object_id + 1 WHERE world_id = NEW.world_id AND next_object_id <= NEW.object_id; END;
        """,
        """
        CREATE TRIGGER trg_enemy_instances_advance_object_id AFTER INSERT ON enemy_instances BEGIN UPDATE worlds SET next_object_id = NEW.object_id + 1 WHERE world_id = NEW.world_id AND next_object_id <= NEW.object_id; END;
        """,
        """
        CREATE TRIGGER trg_item_instances_advance_object_id AFTER INSERT ON item_instances BEGIN UPDATE worlds SET next_object_id = NEW.item_instance_id + 1 WHERE world_id = NEW.world_id AND next_object_id <= NEW.item_instance_id; END;
        """,
        """
        CREATE TRIGGER trg_placed_cube_instances_advance_object_id AFTER INSERT ON placed_cube_instances BEGIN UPDATE worlds SET next_object_id = NEW.object_id + 1 WHERE world_id = NEW.world_id AND next_object_id <= NEW.object_id; END;
        """,
        """
        CREATE TRIGGER trg_player_profiles_set_updated_utc AFTER UPDATE ON player_profiles FOR EACH ROW WHEN NEW.updated_utc = OLD.updated_utc BEGIN UPDATE player_profiles SET updated_utc = strftime('%Y-%m-%dT%H:%M:%fZ', 'now') WHERE player_name = NEW.player_name; END;
        """,
        """
        CREATE TRIGGER trg_terrain_cell_overrides_advance_object_id AFTER INSERT ON terrain_cell_overrides BEGIN UPDATE worlds SET next_object_id = NEW.object_id + 1 WHERE world_id = NEW.world_id AND next_object_id <= NEW.object_id; END;
        """
    ];

    [WorldLookFact("R134")]
    public void ACharacterAndAWorldOfTheBaseLoadWholeAndAreWrittenInTheSameForm()
    {
        using MigrationTestDatabase old = new();
        old.ExecuteScript("PRAGMA foreign_keys = OFF;\n" + string.Join("\n", DatabaseAtTheBase));
        SqlitePools.Release(old.DatabasePath);
        using MigrationTestDatabase fresh = new();

        using (ServerPersistenceBundle from = Open(old))
        using (ServerPersistenceBundle to = Open(fresh))
        {
            Copy(from, to);
        }

        SqlitePools.Release(old.DatabasePath);
        SqlitePools.Release(fresh.DatabasePath);
        string? fault = Fault(DatabaseAtTheBase, SaveDump.Lines(fresh.DatabasePath));
        Assert.True(fault == null, $"R134: looked for the character and world of the base, loaded and written again in the same form; {fault}");
    }

    [WorldLookFact("R134")]
    public void ASettingsFileOfTheBaseLoadsWithTheSameValues()
    {
        string folder = Directory.CreateTempSubdirectory("dream-settings-").FullName;
        try
        {
            string path = Path.Combine(folder, "client.txt");
            File.WriteAllText(path, SettingsAtTheBase);
            Late late = new("R134");
            Type text = late.Type("DesktopClientTextConfig");
            object config = late.Call(text, "LoadOrCreate", path)!;
            string written = (string)late.Call(text, "Serialize", config)!;

            List<string> lost = Lost(SettingsAtTheBase, written);
            Assert.True(lost.Count == 0, $"R134: looked for every value of the base's settings file after loading it, {lost.Count} are gone: {string.Join("; ", lost)}");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [WorldLookFact("R134")]
    public void TheMeasureRefusesAChangedValueAndAChangedFormAndAcceptsANewSetting()
    {
        Assert.Empty(Lost(SettingsAtTheBase, SettingsAtTheBase + "\nnew_setting=1\n"));
        Assert.Single(Lost(SettingsAtTheBase, SettingsAtTheBase.Replace("msaa=2", "msaa=4", StringComparison.Ordinal)));
        Assert.Null(Fault(DatabaseAtTheBase, DatabaseAtTheBase));
        Assert.NotNull(Fault(DatabaseAtTheBase, [.. DatabaseAtTheBase.Select(line => line.Replace(",345,", ",344,", StringComparison.Ordinal))]));
        Assert.NotNull(Fault(DatabaseAtTheBase, [.. DatabaseAtTheBase.Where(line => !line.StartsWith("INSERT INTO player_quests", StringComparison.Ordinal))]));
        Assert.NotNull(Fault(DatabaseAtTheBase, [.. DatabaseAtTheBase, "CREATE TABLE more (x INTEGER);"]));
    }

    private static ServerPersistenceBundle Open(MigrationTestDatabase db) =>
        ServerBootstrap.CreatePersistenceBundle(db.DatabasePath, MigrationTestDatabase.InitScriptPath, start: new ServerStartOptions(null));

    // Everything of the character and the world is read from one and written into the other through the game's own
    // repositories, so that a value that is not loaded, or is written otherwise, shows in the rows.
    private static void Copy(ServerPersistenceBundle from, ServerPersistenceBundle to)
    {
        PersistedPlayerProfile? profile = from.PlayerProfiles.TryGet(Name);
        Assert.True(profile != null, "R134: looked for the character of the base, loaded none");
        to.PlayerProfiles.Save(profile!.Value);

        IWorldPersistenceRepository world = from.World;
        foreach (PersistedItemInstance item in world.LoadItemInstances())
        {
            to.World.SaveItemInstance(item);
        }

        PersistedPlayerInventory inventory = world.LoadPlayerInventory(Name);
        foreach (PersistedInventorySlot slot in inventory.Slots)
        {
            to.World.SaveInventorySlot(slot);
        }

        to.World.SaveStarterKitGrant(Name, inventory.StarterKitVersion ?? 0);
        to.World.ApplyWalletDelta(Name, inventory.Gold);
        foreach (PersistedQuickbarSlot slot in inventory.Quickbar ?? [])
        {
            to.World.SaveQuickbarSlot(slot);
        }

        foreach (PersistedQuest quest in inventory.Quests ?? [])
        {
            to.World.SaveQuestProgress(quest);
        }

        if (world.TryGetPlayerWorldState(Name) is { } state)
        {
            to.World.SavePlayerWorldState(state);
        }

        foreach (PersistedPlacedCube cube in world.LoadPlacedCubes())
        {
            to.World.SavePlacedCube(cube);
        }

        foreach (PersistedCubeFracturePiece piece in world.LoadCubeFracturePieces())
        {
            to.World.SaveCubeFracturePiece(piece);
        }

        foreach (PersistedEnemyInstance enemy in world.LoadActiveEnemies())
        {
            to.World.SaveEnemyInstance(enemy);
        }

        // The account is found by its token, and the join writes it.
        to.Accounts!.RecordJoin(TestAccountTokens.KeyFor(Name), new Dream.Simulation.Characters.CharacterKey(Name), true, new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc));
    }

    // Null when both hold the same tables and rows. The time of writing and the random seed of a world are not data.
    private static string? Fault(IReadOnlyList<string> pinned, IReadOnlyList<string> written)
    {
        static IEnumerable<string> Plain(IEnumerable<string> lines) => lines.Select(line => Regex.Replace(
            Regex.Replace(line, @"'(?!2026-01-02T03:04:05)\d{4}-\d\d-\d\dT[\d:.]+Z'", "'<time>'"),
            @"'\d{12,}'", "'<seed>'"));

        string[] missing = [.. Plain(pinned).Except(Plain(written))];
        string[] added = [.. Plain(written).Except(Plain(pinned))];
        return missing.Length + added.Length == 0
            ? null
            : $"{missing.Length} lines of the base are not there, first: {missing.FirstOrDefault()}; {added.Length} lines are new, first: {added.FirstOrDefault()}";
    }

    private static List<string> Lost(string pinned, string written)
    {
        static IEnumerable<string> Values(string text) => text.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0 && !line.StartsWith('#'));
        return [.. Values(pinned).Except(Values(written))];
    }
}
