-- Main content fetched from the entry's own page (GET /entries/{id}/article), cached; '' = not fetched yet.
ALTER TABLE entries ADD COLUMN article TEXT NOT NULL DEFAULT '';
