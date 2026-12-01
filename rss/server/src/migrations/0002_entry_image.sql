-- Representative image per entry (media:thumbnail/content, image enclosure or first <img>) for the picture grid.
ALTER TABLE entries ADD COLUMN image TEXT NOT NULL DEFAULT '';
-- Drop conditional-GET validators once so the next fetch returns full bodies and fills images for existing entries.
UPDATE feeds SET etag = '', last_modified = '';
