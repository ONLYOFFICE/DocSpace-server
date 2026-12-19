<?php
// Copied into the live config by the image on install (see ConnectionStringManager.AddNextcloud).
// The integration tests connect with wrong passwords on purpose; without this Nextcloud would
// start delaying every answer from the portal's address, past the third-party request timeout.
$CONFIG = [
  'auth.bruteforce.protection.enabled' => false,
  'ratelimit.protection.enabled' => false,
  // The portal sends the password with every WebDAV request and Nextcloud verifies its hash each time. With the
  // default Argon2 cost that was about 125 ms of a 140 ms PROPFIND here (measured 2026-12-18); the cheapest cost
  // leaves about 35 ms. The accounts of this server exist for one test run.
  'hashingThreads' => 1,
  'hashingMemoryCost' => 8,
  'hashingTimeCost' => 1,
  // A new account's first request copies the sample files into its home: 3.5 to 5.7 s of a test that creates an
  // account in a full run of the Files suite (measured 2026-12-19). No test reads those files.
  'skeletondirectory' => '',
  'templatedirectory' => '',
];
