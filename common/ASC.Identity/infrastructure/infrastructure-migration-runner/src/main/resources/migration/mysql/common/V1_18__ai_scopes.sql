-- The scopes of the AI routes. IGNORE: on a database the DocSpace migration runner
-- has already seeded, the rows are there and this statement adds nothing.
INSERT IGNORE INTO identity_scopes (name, `group`, `type`)
VALUES
    ('ai:read', 'ai', 'read'),
    ('ai:write', 'ai', 'write');
