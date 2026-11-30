// PLANNED (M7): A card sent to a group: organiser, respond-by date, confirmed date.
// Connects to: backend/src/Plannr.Data/Entities/ActivityCard.cs,
//   backend/src/Plannr.Data/Entities/Group.cs, backend/src/Plannr.Data/Entities/PlanStatus.cs
// Notes for M7 (D55): points at the card, never copies it; members see the card read-only
//   through the plan, never in their own wishlist; deleting a card in an open plan is a 409.
// TODO(R4.1): the plan tables (docs/guides/rest-of-server.md).
// Tracked in docs/structure.json; remove this header and the entry when it's built.
