# The built archives of the system plugins `meet` and `chat`, from the docspace-plugins repository on GitHub, for a
# development stack without a built checkout of it (MeetChatConfiguration.InstallPlugins). BuildKit asks the
# repository for the ref's commit on every build and builds again only when it moved. A ref without the plugin is not a
# failed build: it gives an empty file `no-plugin` instead of the archive, and the AppHost tries its next ref.
FROM node:24-slim AS build
ARG PLUGINS_REF
ARG PLUGIN
ADD https://github.com/ONLYOFFICE/docspace-plugins.git#${PLUGINS_REF} /src
WORKDIR /src/${PLUGIN}
RUN mkdir /out && if [ -f package.json ]; then \
        yarn install --frozen-lockfile --ignore-engines && yarn build && cp dist/plugin.zip /out/; \
    else \
        echo "no plugin ${PLUGIN} at ${PLUGINS_REF}" && touch /out/no-plugin; \
    fi

FROM scratch
COPY --from=build /out/ /
