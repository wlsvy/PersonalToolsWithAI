-- Change times (Unix ms) for last-writer-wins sync between machines.
ALTER TABLE feeds ADD COLUMN updated_at INTEGER NOT NULL DEFAULT 0;      -- subscribed / folder changed
ALTER TABLE entries ADD COLUMN read_at INTEGER NOT NULL DEFAULT 0;       -- read flag last changed
ALTER TABLE entries ADD COLUMN starred_at INTEGER NOT NULL DEFAULT 0;    -- starred flag last changed

-- Deleted subscriptions, so a delete on one machine wins over an older copy on another.
CREATE TABLE feed_tombstones (
	url        TEXT PRIMARY KEY,
	deleted_at INTEGER NOT NULL
);

-- Existing stars predate the clock; stamp them so they still reach other machines.
UPDATE entries SET starred_at = CAST(strftime('%s', 'now') AS INTEGER) * 1000 WHERE starred = 1;
