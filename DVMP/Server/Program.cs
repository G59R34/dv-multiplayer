using DVMP.Server;

string root = AppContext.BaseDirectory;
await ServerApp.RunAsync(root);
