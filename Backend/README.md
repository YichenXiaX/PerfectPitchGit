# Comet Catcher backend

The game uses Firebase Authentication, Cloud Firestore, and Firebase Hosting. Its current design has no Cloud Functions, Extensions, Analytics, or custom application server. The client uses REST APIs in Unity and WebGL.

- [Project overview](../README.md)
- [Setup, permissions, and Hosting](firebase/README.md)
- [Research schema and timing limits](firebase/RESEARCH-DATA.md)
- [Architecture](../docs/ARCHITECTURE.md)
- [Verification](../docs/TESTING.md)

Verified accounts save progress whether they accept or decline research participation. Detailed normal-game trial/note writes require current accepted consent. Tutorial practice is excluded. Stable IDs and conditional commits protect against duplicate retries.

The source is 0.2.0; the permanent site serves the November 14 release while newer changes remain on a preview. [Release history](../CHANGELOG.md) distinguishes code from deployment. Historical migration/release notes are [archived](../docs/history/backend-notes-through-nov24.md).
