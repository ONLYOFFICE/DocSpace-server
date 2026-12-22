FROM node:26.15.0-alpine

WORKDIR /app

# Node.js 25+ images ship no corepack and Node.js 26+ images no yarn; yarn 1.22.22 is the one the Node.js 24 and 25 images had
RUN npm install -g yarn@1.22.22 && npm cache clean --force

# Copy package.json and yarn.lock files
COPY package.json yarn.lock ./
COPY .yarn ./.yarn
COPY patches ./patches

# Install dependencies
RUN yarn install --immutable

# Copy application code
COPY . .

# Expose the port the app runs on
EXPOSE 1900

# Command to run the application
CMD ["node", "server/webDavServer.js"]
