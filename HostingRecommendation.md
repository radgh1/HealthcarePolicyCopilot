For this .NET 8 Blazor Server + ASP.NET Core API project, I’d use **Render** for a free public demo. It supports Docker/.NET services, GitHub deployments, TLS, and custom domains.

One catch: the app currently runs as two server processes—Web and API. Render provides 750 shared free instance-hours monthly, and free services sleep after 15 minutes. Hosting both separately can exhaust that allowance if they receive steady traffic. For a demo, the cleanest approach is to combine the API and Blazor UI into one deployable service first. [Render free-tier details](https://render.com/docs/free)

Other options:

- **Koyeb** — one free web-service instance, Git deployment, and Docker support. A good Render alternative after combining the two services. [Koyeb documentation](https://www.koyeb.com/docs/reference/instances)
- **Google Cloud Run** — supports containers, scales to zero, and has a recurring free allowance. More configuration than Render and requires a billing account, but it can host the Web and API as separate services economically. [Cloud Run free-tier limits](https://docs.cloud.google.com/free/docs/free-cloud-features)
- **Azure Container Apps** — the best architectural match to the project’s Azure roadmap, with scale-to-zero and a monthly free allowance. It is less Vercel-like and requires more setup. Avoid Azure App Service’s F1 tier for this interactive two-service app.

Important: treat any free host as a **synthetic-data demo only**. None of this establishes HIPAA compliance or authorizes storing PHI, and the application’s in-memory documents and reviews disappear whenever the service restarts.

**My recommendation: Render + combine Web/API into one container.** That will give you the simplest free deployment and one public URL.