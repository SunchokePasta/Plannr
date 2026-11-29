// PLANNED (M4): INotificationService in the API: a hub message if the user's app is open, else an
//   Expo push. The ResultAnnouncer calls it (D37).
// Connects to: backend/src/Plannr.Api/Hubs/UpdatesHub.cs,
//   backend/src/Plannr.Services/Services/ExpoPushClient.cs,
//   backend/src/Plannr.Api/HandOffs/ResultAnnouncer.cs
// TODO(C1.2): CaptureFinishedAsync tells the user's open apps through the hub. Push is M7.
// Tracked in docs/structure.json; remove this header and the entry when it's built.
