# The built archives of the system plugins `meet` and `chat`, from the docspace-plugins repository on GitHub, for a
# development stack without a built checkout of it (MeetChatConfiguration.InstallPlugins). BuildKit asks the
# repository for the ref's commit on every build and builds again only when it moved.
FROM node:24-slim AS build
ARG PLUGINS_REF
ARG PLUGIN
ADD https://github.com/ONLYOFFICE/docspace-plugins.git#${PLUGINS_REF} /src
WORKDIR /src/${PLUGIN}
RUN test -f package.json || { echo "no plugin ${PLUGIN} at ${PLUGINS_REF}"; exit 1; }
RUN yarn install --frozen-lockfile --ignore-engines && yarn build

FROM scratch
ARG PLUGIN
COPY --from=build /src/${PLUGIN}/dist/plugin.zip /plugin.zip
