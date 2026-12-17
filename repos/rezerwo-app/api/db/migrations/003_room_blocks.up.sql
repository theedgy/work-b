CREATE TABLE room_blocks(id INTEGER PRIMARY KEY,room_id INTEGER NOT NULL REFERENCES rooms(id),starts_at_utc TEXT NOT NULL,ends_at_utc TEXT NOT NULL,reason TEXT NOT NULL);
CREATE INDEX ix_room_blocks_room_time ON room_blocks(room_id,starts_at_utc,ends_at_utc);
