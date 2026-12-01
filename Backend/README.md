# Comet Catcher backend

The game uses Firebase Authentication, Cloud Firestore, and Firebase Hosting. Its current design has no Cloud Functions, Extensions, Analytics, or custom application server. The client uses REST APIs in Unity and WebGL.

- [Project overview](../README.md)
- [Setup, permissions, and Hosting](firebase/README.md)
- [Research schema and timing limits](firebase/RESEARCH-DATA.md)
- [Architecture](../docs/ARCHITECTURE.md)
- [Verification](../docs/TESTING.md)

Verified accounts save progress whether they accept or decline research participation. Detailed normal-game trial/note writes require current accepted consent. Tutorial practice is excluded. Stable IDs and conditional commits protect against duplicate retries.

Version 0.2.0 is live as of November 30, 2026; the exact tested preview was promoted without rebuilding or changing Firebase rules or player data. [Release history](../CHANGELOG.md) distinguishes code from deployment. Historical migration/release notes are [archived](../docs/history/backend-notes-through-nov24.md).
